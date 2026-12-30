-- V015 支付订单与打印模板
CREATE TABLE IF NOT EXISTS sys_pay_order (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    out_trade_no VARCHAR(64) NOT NULL,
    channel VARCHAR(32) NOT NULL,
    subject VARCHAR(200) NOT NULL,
    amount DECIMAL(18,2) NOT NULL,
    status INTEGER NOT NULL DEFAULT 0,
    transaction_id VARCHAR(128) NULL,
    pay_params TEXT NULL,
    paid_time DATETIME NULL,
    refund_time DATETIME NULL,
    remark VARCHAR(500) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_pay_order_out_trade_no ON sys_pay_order (out_trade_no);
CREATE INDEX IF NOT EXISTS ix_sys_pay_order_status ON sys_pay_order (status);

CREATE TABLE IF NOT EXISTS sys_print_template (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    name VARCHAR(128) NOT NULL,
    code VARCHAR(64) NOT NULL,
    content TEXT NOT NULL,
    remark VARCHAR(500) NULL,
    status INTEGER NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_sys_print_template_code ON sys_print_template (code);
