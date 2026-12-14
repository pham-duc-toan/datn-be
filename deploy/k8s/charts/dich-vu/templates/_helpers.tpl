{{- define "dichvu.name" -}}
{{- default .Release.Name .Values.name -}}
{{- end -}}

{{- define "dichvu.selectorLabels" -}}
app.kubernetes.io/name: {{ include "dichvu.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end -}}

{{- define "dichvu.labels" -}}
{{ include "dichvu.selectorLabels" . }}
app.kubernetes.io/part-of: datn
app.kubernetes.io/managed-by: {{ .Release.Service }}
helm.sh/chart: {{ .Chart.Name }}-{{ .Chart.Version }}
{{- end -}}

{{/* Cac bien bi mat duoc nhac trong env qua $(TEN) — duy nhat, da sap xep. Tra ve JSON danh sach. */}}
{{- define "dichvu.secretRefs" -}}
{{- $refs := dict -}}
{{- range $k, $v := .Values.env -}}
{{- range $m := regexFindAll "\\$\\(([A-Za-z0-9_]+)\\)" (toString $v) -1 -}}
{{- $_ := set $refs (trimSuffix ")" (trimPrefix "$(" $m)) true -}}
{{- end -}}
{{- end -}}
{{- keys $refs | sortAlpha | toJson -}}
{{- end -}}
