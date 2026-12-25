-- u15_test_rows.sql : test-only synthetic rows for the u15 test backoffice DB (measurement PC , port 3317 only)
-- basis: measurement plan 7 P5 (direct INSERT , synthetic values) , 4 L4-1 / L4-2 pre-state
-- columns checked against shipped DDL at the fixed SHA (installer/backoffice/00 , 10 , 11 , 30 , 31 , 32) - rule 13
-- no real business number , no real company , no real mail domain (example.invalid) , no secret values
-- ASCII only on purpose (PowerShell 5.1 pipes native stdin as ASCII)
-- labels: ACT01 = active tenant (L4-1) , TRL01 = trial tenant (L4-2) , RS01 = reseller for the reseller login (L3-3)

INSERT INTO resellers
    (reseller_id, reseller_code, reseller_name, biz_no, ceo_name, contact_email, join_date, status)
VALUES
    ('a15a0000-0000-4000-8000-0000000000f1', 'U15RS01', 'U15 SYNTH RESELLER 01', '000-00-00015', 'U15 SYNTH CEO', 'rs01@example.invalid', CURDATE(), 'active');

INSERT INTO tenants
    (tenant_id, platform_id, tenant_code, company_name, email, domain_alias, reseller_id, status, trial_ends_at, owner_email)
VALUES
    ('a15a0000-0000-4000-8000-000000000001', NULL, 'U15ACT01', 'U15 SYNTH ACTIVE 01', 'act01@example.invalid', 'u15act01.example.invalid', NULL, 'active', NULL, 'act01@example.invalid'),
    ('a15a0000-0000-4000-8000-000000000002', NULL, 'U15TRL01', 'U15 SYNTH TRIAL 01', 'trl01@example.invalid', 'u15trl01.example.invalid', NULL, 'trial', DATE_ADD(UTC_TIMESTAMP(6), INTERVAL 14 DAY), 'trl01@example.invalid');

INSERT INTO tenant_devices
    (device_id, tenant_id, device_type, device_name, fingerprint, status, registered_at)
VALUES
    ('a15ad000-0000-4000-8000-000000000001', 'a15a0000-0000-4000-8000-000000000001', 'pc', 'U15 SYNTH PC ACT01', 'a15a000000000000000000000000000000000000000000000000000000000001', 'approved', UTC_TIMESTAMP(6)),
    ('a15ad000-0000-4000-8000-000000000002', 'a15a0000-0000-4000-8000-000000000002', 'pc', 'U15 SYNTH PC TRL01', 'a15a000000000000000000000000000000000000000000000000000000000002', 'approved', UTC_TIMESTAMP(6));

INSERT INTO tenant_etax_settings
    (tenant_id)
VALUES
    ('a15a0000-0000-4000-8000-000000000001'),
    ('a15a0000-0000-4000-8000-000000000002');

INSERT INTO tenant_rewards
    (tenant_id, reward_type, reward_value, reason, granted_by)
VALUES
    ('a15a0000-0000-4000-8000-000000000001', 'month', 1.00, 'u15 synthetic', 'u15-seed'),
    ('a15a0000-0000-4000-8000-000000000002', 'month', 1.00, 'u15 synthetic', 'u15-seed');

INSERT INTO serial_verify_attempts
    (tenant_id, submitted_hash, client_ip, client_fingerprint, result)
VALUES
    ('a15a0000-0000-4000-8000-000000000001', 'a15a5e00000000000000000000000000000000000000000000000000000000a1', '127.0.0.1', 'u15-synth-fp-act01', 'fail'),
    ('a15a0000-0000-4000-8000-000000000002', 'a15a5e00000000000000000000000000000000000000000000000000000000a2', '127.0.0.1', 'u15-synth-fp-trl01', 'fail');

INSERT INTO landing_signups
    (signup_token, biz_no_hash, company_name, email, phone, plan_type, desired_domain, agree_terms, agree_privacy, status, tenant_id)
VALUES
    ('u15-sig-act01', 'u15-synth-biz-hash-act01', 'U15 SYNTH ACTIVE 01', 'act01@example.invalid', '010-0000-0001', 'basic', 'u15act01', 1, 1, 'approved', 'a15a0000-0000-4000-8000-000000000001'),
    ('u15-sig-trl01', 'u15-synth-biz-hash-trl01', 'U15 SYNTH TRIAL 01', 'trl01@example.invalid', '010-0000-0002', 'basic', 'u15trl01', 1, 1, 'approved', 'a15a0000-0000-4000-8000-000000000002');

INSERT INTO tenant_payments
    (payment_id, order_id, signup_token, payment_key, amount, method, status, approved_at, approved_at_dt)
VALUES
    ('a15ab000-0000-4000-8000-000000000001', 'U15-ORD-ACT01', 'u15-sig-act01', 'u15-synth-paykey-act01', 1000, 'card', 'confirmed', '2026-12-24T09:00:00', '2026-12-24 09:00:00'),
    ('a15ab000-0000-4000-8000-000000000002', 'U15-ORD-TRL01', 'u15-sig-trl01', 'u15-synth-paykey-trl01', 1000, 'card', 'confirmed', '2026-12-24T09:00:00', '2026-12-24 09:00:00');
