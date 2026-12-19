using System.Data;
using Core.Interfaces;
using Core.Models;
using Data;
using Microsoft.EntityFrameworkCore;

namespace Application.Services
{
    public sealed class SaleInstallmentService
    {
        private readonly AppDbContext _context;
        private readonly ITenantProvider _tenantProvider;

        public SaleInstallmentService(AppDbContext context, ITenantProvider tenantProvider)
        {
            _context = context;
            _tenantProvider = tenantProvider;
        }

        public async Task<List<ReceivableDto>> GetOpenReceivablesAsync()
        {
            var tenantId = _tenantProvider.GetTenantId();
            var receivables = await (
                from plan in _context.SalePaymentPlans.AsNoTracking()
                join sale in _context.Ventas.AsNoTracking() on plan.SaleId equals sale.IdFactura
                join client in _context.Clientes.AsNoTracking() on sale.IdCliente equals client.Id
                where plan.TenantId == tenantId && plan.OutstandingBalance > 0
                orderby sale.FechaCreacion descending
                select new ReceivableDto
                {
                    SaleId = sale.IdFactura,
                    InvoiceNumber = sale.NumeroFactura ?? string.Empty,
                    ClientName = client.nombre + " " + client.apellidos,
                    ClientDocument = client.numDocumento,
                    SaleDate = sale.FechaCreacion ?? DateTime.MinValue,
                    TotalAmount = plan.TotalAmount,
                    InitialPayment = plan.InitialPayment,
                    InitialPaymentMethod = plan.InitialPaymentMethod,
                    OutstandingBalance = plan.OutstandingBalance
                }).ToListAsync();

            var saleIds = receivables.Select(item => item.SaleId).ToArray();
            var plansBySaleId = await _context.SalePaymentPlans.AsNoTracking()
                .Where(plan => plan.TenantId == tenantId && saleIds.Contains(plan.SaleId))
                .Select(plan => new { plan.SaleId, plan.Id })
                .ToDictionaryAsync(plan => plan.SaleId, plan => plan.Id);
            var planIds = plansBySaleId.Values.ToList();
            var installments = await _context.SaleInstallments.AsNoTracking()
                .Where(installment => installment.TenantId == tenantId
                    && planIds.Contains(installment.SalePaymentPlanId))
                .OrderBy(installment => installment.InstallmentNumber)
                .ToListAsync();
            var installmentIds = installments.Select(installment => installment.Id).ToList();
            var payments = await _context.SaleInstallmentPayments.AsNoTracking()
                .Where(payment => payment.TenantId == tenantId
                    && installmentIds.Contains(payment.SaleInstallmentId))
                .OrderBy(payment => payment.PaidAt)
                .ToListAsync();
            var paymentsByInstallment = payments
                .GroupBy(payment => payment.SaleInstallmentId)
                .ToDictionary(group => group.Key, group => group.Select(payment => new InstallmentPaymentDto
                {
                    Amount = payment.Amount,
                    PaymentMethod = payment.PaymentMethod,
                    PaidAt = payment.PaidAt
                }).ToList());

            foreach (var receivable in receivables)
            {
                var planId = plansBySaleId[receivable.SaleId];
                receivable.Installments = installments
                    .Where(installment => installment.SalePaymentPlanId == planId)
                    .Select(installment => new ReceivableInstallmentDto
                    {
                        Id = installment.Id,
                        InstallmentNumber = installment.InstallmentNumber,
                        DueDate = installment.DueDate,
                        Amount = installment.Amount,
                        PaidAmount = installment.PaidAmount,
                        Balance = installment.Amount - installment.PaidAmount,
                        Status = installment.Status,
                        Payments = paymentsByInstallment.TryGetValue(installment.Id, out var installmentPayments)
                            ? installmentPayments
                            : new List<InstallmentPaymentDto>()
                    })
                    .ToList();
            }

            return receivables;
        }

        public async Task RecordPaymentAsync(int installmentId, RecordInstallmentPaymentRequest request)
        {
            if (request.Amount <= 0
                || request.Amount != Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero))
                throw new ArgumentException("El valor del pago debe ser mayor que cero y tener máximo dos decimales.");
            if (!new[] { "Efectivo", "Tarjeta", "Transferencia" }.Contains(request.PaymentMethod))
                throw new ArgumentException("Selecciona un método de pago válido.");

            var tenantId = _tenantProvider.GetTenantId();
            var recordedBy = _tenantProvider.GetUserId();
            var paidAt = DateTime.UtcNow;
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            var installmentUpdated = await _context.SaleInstallments
                .Where(installment => installment.Id == installmentId
                    && installment.TenantId == tenantId
                    && installment.Status != "paid"
                    && installment.Amount - installment.PaidAmount >= request.Amount)
                .ExecuteUpdateAsync(updates => updates
                    .SetProperty(installment => installment.PaidAmount, installment => installment.PaidAmount + request.Amount)
                    .SetProperty(
                        installment => installment.Status,
                        installment => installment.PaidAmount + request.Amount >= installment.Amount ? "paid" : "partial")
                    .SetProperty(
                        installment => installment.PaidAt,
                        installment => installment.PaidAmount + request.Amount >= installment.Amount ? paidAt : installment.PaidAt));

            if (installmentUpdated == 0)
                throw new InvalidOperationException("La cuota no existe, ya está pagada o el valor supera su saldo pendiente.");

            var paymentPlanId = await _context.SaleInstallments
                .Where(installment => installment.Id == installmentId && installment.TenantId == tenantId)
                .Select(installment => installment.SalePaymentPlanId)
                .SingleAsync();
            var planUpdated = await _context.SalePaymentPlans
                .Where(plan => plan.Id == paymentPlanId
                    && plan.TenantId == tenantId
                    && plan.OutstandingBalance >= request.Amount)
                .ExecuteUpdateAsync(updates => updates
                    .SetProperty(plan => plan.OutstandingBalance, plan => plan.OutstandingBalance - request.Amount));
            if (planUpdated == 0)
                throw new InvalidOperationException("El pago supera el saldo pendiente de la venta.");

            _context.SaleInstallmentPayments.Add(new SaleInstallmentPayment
            {
                SaleInstallmentId = installmentId,
                TenantId = tenantId,
                Amount = request.Amount,
                PaymentMethod = request.PaymentMethod,
                RecordedBy = recordedBy,
                PaidAt = paidAt
            });
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
    }
}
