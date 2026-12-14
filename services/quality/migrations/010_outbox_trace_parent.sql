-- Giam sat (docs/giam-sat-va-k8s.md): traceparent W3C cua request / tin da sinh ra event, chep luc ghi dong outbox.
-- Dispatcher gui BAT DONG BO (khong con request goc) nen can luu lai de span gui + span nhan noi tiep trace cua request.
-- Cung cot trace_parent varchar(55) voi bang outbox cua cac service C# (OutboxMessageConfiguration).
ALTER TABLE outbox ADD COLUMN IF NOT EXISTS trace_parent varchar(55) NULL;
