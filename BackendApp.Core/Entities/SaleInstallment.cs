namespace Core.Models
{
    public sealed class InstallmentFeatureDto
    {
        public bool Enabled { get; set; }
    }

    public sealed class RecordInstallmentPaymentRequest
    {
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
    }

    public sealed class ReceivableDto
    {
        public int SaleId { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public string ClientName { get; set; } = string.Empty;
        public string ClientDocument { get; set; } = string.Empty;
        public DateTime SaleDate { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal InitialPayment { get; set; }
        public string InitialPaymentMethod { get; set; } = string.Empty;
        public decimal OutstandingBalance { get; set; }
        public List<ReceivableInstallmentDto> Installments { get; set; } = new();
    }

    public sealed class ReceivableInstallmentDto
    {
        public int Id { get; set; }
        public int InstallmentNumber { get; set; }
        public DateTime DueDate { get; set; }
        public decimal Amount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal Balance { get; set; }
        public string Status { get; set; } = string.Empty;
        public List<InstallmentPaymentDto> Payments { get; set; } = new();
    }

    public sealed class InstallmentPaymentDto
    {
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
        public DateTime PaidAt { get; set; }
    }

    public sealed class SalePaymentPlan
    {
        public int Id { get; set; }
        public int SaleId { get; set; }
        public int TenantId { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal InitialPayment { get; set; }
        public string InitialPaymentMethod { get; set; } = string.Empty;
        public int InstallmentCount { get; set; }
        public decimal OutstandingBalance { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public sealed class SaleInstallment
    {
        public int Id { get; set; }
        public int SalePaymentPlanId { get; set; }
        public int TenantId { get; set; }
        public int InstallmentNumber { get; set; }
        public DateTime DueDate { get; set; }
        public decimal Amount { get; set; }
        public decimal PaidAmount { get; set; }
        public string Status { get; set; } = "pending";
        public DateTime? PaidAt { get; set; }
    }

    public sealed class SaleInstallmentPayment
    {
        public int Id { get; set; }
        public int SaleInstallmentId { get; set; }
        public int TenantId { get; set; }
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
        public int RecordedBy { get; set; }
        public DateTime PaidAt { get; set; }
    }
}
