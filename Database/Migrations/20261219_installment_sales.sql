BEGIN;

ALTER TABLE companies
    ADD COLUMN installment_payments_enabled BOOLEAN NOT NULL DEFAULT FALSE;

CREATE TABLE sale_payment_plans (
    id SERIAL PRIMARY KEY,
    sale_id INTEGER NOT NULL UNIQUE REFERENCES ventas(id_factura) ON DELETE CASCADE,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    total_amount NUMERIC(12, 2) NOT NULL CHECK (total_amount > 0),
    initial_payment NUMERIC(12, 2) NOT NULL CHECK (initial_payment >= 0 AND initial_payment < total_amount),
    initial_payment_method VARCHAR(30) NOT NULL,
    installment_count INTEGER NOT NULL CHECK (installment_count BETWEEN 1 AND 48),
    outstanding_balance NUMERIC(12, 2) NOT NULL CHECK (outstanding_balance >= 0),
    created_at TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW()
);

CREATE INDEX ix_sale_payment_plans_tenant_balance
    ON sale_payment_plans (tenant_id, outstanding_balance);

CREATE TABLE sale_installments (
    id SERIAL PRIMARY KEY,
    sale_payment_plan_id INTEGER NOT NULL REFERENCES sale_payment_plans(id) ON DELETE CASCADE,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    installment_number INTEGER NOT NULL CHECK (installment_number > 0),
    due_date DATE NOT NULL,
    amount NUMERIC(12, 2) NOT NULL CHECK (amount > 0),
    paid_amount NUMERIC(12, 2) NOT NULL DEFAULT 0 CHECK (paid_amount >= 0 AND paid_amount <= amount),
    status VARCHAR(20) NOT NULL DEFAULT 'pending' CHECK (status IN ('pending', 'partial', 'paid')),
    paid_at TIMESTAMP WITH TIME ZONE,
    UNIQUE (sale_payment_plan_id, installment_number)
);

CREATE INDEX ix_sale_installments_tenant_status_due
    ON sale_installments (tenant_id, status, due_date);

CREATE TABLE sale_installment_payments (
    id SERIAL PRIMARY KEY,
    sale_installment_id INTEGER NOT NULL REFERENCES sale_installments(id) ON DELETE CASCADE,
    tenant_id INTEGER NOT NULL REFERENCES tenants(id),
    amount NUMERIC(12, 2) NOT NULL CHECK (amount > 0),
    payment_method VARCHAR(30) NOT NULL CHECK (payment_method IN ('Efectivo', 'Tarjeta', 'Transferencia')),
    recorded_by INTEGER NOT NULL REFERENCES usuarios(id),
    paid_at TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW()
);

CREATE INDEX ix_sale_installment_payments_tenant_installment
    ON sale_installment_payments (tenant_id, sale_installment_id);

COMMIT;
