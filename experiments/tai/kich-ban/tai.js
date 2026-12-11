// Bo do tai G3 — mot script, chon kich ban bang bien KB (dang_nhap | cho | nop_bai | cong_link | thong_bao | tim_kiem).
// Mo hinh MO (ramping-arrival-rate): k6 day dung so yeu cau / giay da dinh, khong cho he thong tra loi xong moi gui tiep
// — dung cach nguoi dung that den, nen thay ro diem bao hoa (do tre p95 vot, loi tang, k6 thieu VU).
// Chay: docker run --network host -v <thu muc>:/w grafana/k6:0.54.0 run -e KB=cho -e DINH=400 /w/kich-ban/tai.js
import http from 'k6/http';
import exec from 'k6/execution';
import { check } from 'k6';

const F = JSON.parse(open('/w/ket-qua/fixture.json'));
const KB = __ENV.KB;
const DINH = parseInt(__ENV.DINH || '200');          // yeu cau (luot) / giay o bac cao nhat
const BAC = parseInt(__ENV.BAC || '5');               // so bac tang deu
const GIAY_BAC = parseInt(__ENV.GIAY_BAC || '30');    // moi bac giu bao lau
const G = __ENV.GW || F.gateway;
const GATE = __ENV.GATE || F.gate;
const TU = ['du lieu', 'van ban', 'gan nhan', 'anh', 'phan loai', 'y te', 'giong noi', 'cam xuc', 'nhan dien', 'tieng viet'];

function bac() {
  const s = [];
  for (let i = 1; i <= BAC; i++) {
    s.push({ target: Math.round(DINH * i / BAC), duration: '5s' });
    s.push({ target: Math.round(DINH * i / BAC), duration: GIAY_BAC + 's' });
  }
  return s;
}

export const options = {
  scenarios: {
    [KB]: {
      executor: 'ramping-arrival-rate', startRate: 1, timeUnit: '1s', stages: bac(),
      preAllocatedVUs: Math.min(DINH * 2, 2000), maxVUs: Math.min(DINH * 6, 6000),
    },
  },
  summaryTrendStats: ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
  discardResponseBodies: false,
  thresholds: { http_req_failed: [{ threshold: 'rate<0.5', abortOnFail: false }] },
};

const tok = (i) => F.tokens[i % F.tokens.length];
const hdr = (t) => ({ headers: { Authorization: 'Bearer ' + t, 'Content-Type': 'application/json' }, timeout: '30s' });
const ip = (i) => `10.${(i >> 16) & 255}.${(i >> 8) & 255}.${i & 255}`;

function dangNhap(i) {
  const n = (i % F.n) + 1;
  const r = http.post(G + '/auth/login', JSON.stringify({ email: `tai-g3-${n}@crowd.local`, password: 'Matkhau@123' }),
    { headers: { 'Content-Type': 'application/json' }, tags: { buoc: 'dang_nhap' }, timeout: '30s' });
  check(r, { '200': (x) => x.status === 200 });
}

function cho(i) {
  const r = http.get(G + '/projects/feed?pageSize=20', Object.assign(hdr(tok(i)), { tags: { buoc: 'cho' } }));
  check(r, { '200': (x) => x.status === 200 });
}

function thongBao(i) {
  const r = http.get(G + '/notifications/me?pageSize=20', Object.assign(hdr(tok(i)), { tags: { buoc: 'thong_bao' } }));
  check(r, { '200': (x) => x.status === 200 });
}

function timKiem(i) {
  const q = encodeURIComponent(TU[i % TU.length]);
  const r = http.get(G + `/projects/search?q=${q}&pageSize=20`, Object.assign(hdr(tok(i)), { tags: { buoc: 'tim_kiem' } }));
  check(r, { '200': (x) => x.status === 200 });
}

// Moi labeler gia nop DUNG MOT bai: luot thu i dung token thu i; het token thi dung (k6 bao luot bi bo qua).
const LECH = parseInt(__ENV.LECH || '0');           // nop_bai: bo qua cac luot da dung o lan chay truoc
// Luot thu i = labeler (i mod n) nop vao du an thu floor(i / n): moi cap (nguoi, du an) dung mot lan.
function nopBai(j) {
  const i = j + LECH;
  const n = F.tokens.length;
  const pid = F.du_an_nop[Math.floor(i / n)];
  if (!pid) { return; }
  const h = hdr(F.tokens[i % n]);
  http.post(G + `/projects/${pid}/join`, null, Object.assign({}, h, { tags: { buoc: 'tham_gia' } }));
  const b = http.post(G + `/tasks/projects/${pid}/attempt`, null, Object.assign({}, h, { tags: { buoc: 'bat_dau' } }));
  if (!check(b, { 'bat dau 200': (x) => x.status === 200 || x.status === 201 })) { return; }
  const bai = b.json();
  const answers = bai.questions.map((q) => ({ sampleId: q.sampleId, data: { nhan: { labelIds: ['a'] } } }));
  const r = http.post(G + `/tasks/attempts/${bai.attemptId}/submit`, JSON.stringify({ answers }), Object.assign({}, h, { tags: { buoc: 'nop' } }));
  check(r, { 'nop 200': (x) => x.status === 200 });
}

// Khach vuot link: mo phien (moi luot mot IP khac — gate chan trung IP trong cua so) → tra loi dung → nhan link dich.
function congLink(i) {
  const h = { headers: { 'Content-Type': 'application/json', 'X-Forwarded-For': ip(i + 1) }, timeout: '30s' };
  const s = http.post(GATE + `/g/${F.ma_link}/sessions`, JSON.stringify({ turnstileToken: 'XXXX.DUMMY.TOKEN.XXXX' }),
    Object.assign({}, h, { tags: { buoc: 'mo_phien' } }));
  if (!check(s, { 'mo phien 200': (x) => x.status === 200 })) { return; }
  const p = s.json();
  const answers = {};
  // Gate chon ngau nhien MOT du an dang bat cong (ca du an seed): cau cua du an do tai thi tra dung, du an khac thi chon lop dau
  // (co the truot — van di qua dung duong nop bai; chi luot DAT moi chi tra nguoi chia se).
  const cc = p.labelSchema.tools[0];
  for (const q of p.questions) {
    const dung = q.content && F.cau_cong[q.content.text];
    answers[q.sampleId] = { [cc.name]: { labelIds: [dung || cc.classes[0]] } };
  }
  const n = http.post(GATE + `/g/sessions/${p.sessionId}/submit`, JSON.stringify({ answers }), Object.assign({}, h, { tags: { buoc: 'nop_cong' } }));
  check(n, { 'nop cong 200': (x) => x.status === 200 });
  check(n, { 'dat (co link dich)': (x) => x.status === 200 && !!x.json('redirectUrl') });
}

const VIEC = { dang_nhap: dangNhap, cho: cho, nop_bai: nopBai, cong_link: congLink, thong_bao: thongBao, tim_kiem: timKiem };

export default function () {
  VIEC[KB](exec.scenario.iterationInTest);
}
