using System.ComponentModel.DataAnnotations.Schema;

namespace Core.Models
{
    public class InvoiceRequest
    {
        public string? ClientDocument { get; set; }
        public int idClient { get; set; }

        public string? numInvoice { get; set; }
        public string PaymentMethod { get; set; }
        public List<InvoiceItem> Items { get; set; }
        public bool sendEmail { get; set; }
        public decimal DiscountPercentage { get; set; }
        public bool IsInstallmentSale { get; set; }
        public decimal InitialPayment { get; set; }
        public int InstallmentCount { get; set; }
    }

    public class InvoiceData
    {
        public string ClientName { get; set; }
        public string ClientEmail { get; set; }
        public string ClientPhone { get; set; }
        public string ClientTypeDocument { get; set; }
        public string ClientDocument { get; set; }
        public string PaymentMethod { get; set; }
        public List<InvoiceItem> Items { get; set; }

        public string? InvoiceNumber { get; set; }
        public decimal TotalIva { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal SubtotalAmount { get; set; }
        public decimal DiscountPercentage { get; set; }
        public decimal DiscountAmount { get; set; }
        public bool IsInstallmentSale { get; set; }
        public decimal InitialPayment { get; set; }
        public int InstallmentCount { get; set; }
        public decimal FinancedBalance { get; set; }
    }

    public class InvoiceItem
    {
        public int? Id { get; set; }
        public string ProductName { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal Subtotal => Quantity * UnitPrice;
    }

    public class InvoiceDto
    {
        public int IdFactura { get; set; }
        public int IdCliente { get; set; }
        public int TenantId { get; set; }
        public string NombreCliente { get; set; }
        public string NumeroFactura { get; set; }
        public string JsonFactura { get; set; }
        public string FormaPago { get; set; }
        public DateTime FechaCreacion { get; set; }
    }

    public class DatosEmpresaWrapper
    {
        public DatosEmpresa DatosEmpresa { get; set; }
    }

    public class DatosEmpresa
    {
        public string Nombre { get; set; }
        public string Nit { get; set; }
        public string Direccion { get; set; }
        public string Correo { get; set; }
        public string Celular { get; set; }
    }
}
