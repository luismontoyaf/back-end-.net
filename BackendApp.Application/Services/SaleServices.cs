using System.Text.Json;
using Core.Interfaces;
using Core.Models;
using Data;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace Application.Services
{
    public class SaleService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IProductRepository _productRepository;
        private readonly ITenantProvider _tenantProvider;
        private readonly AppDbContext _context;

        public SaleService(
            IUnitOfWork unitOfWork,
            IProductRepository productRepository,
            ITenantProvider tenantProvider,
            AppDbContext context)
        {
            _unitOfWork = unitOfWork;
            _productRepository = productRepository;
            _tenantProvider = tenantProvider;
            _context = context;
        }

        public async Task<bool> InstallmentPaymentsEnabledAsync()
        {
            var tenantId = _tenantProvider.GetTenantId();
            var companyId = await _context.Tenants
                .AsNoTracking()
                .Where(tenant => tenant.Id == tenantId)
                .Select(tenant => (int?)tenant.CompanyId)
                .FirstOrDefaultAsync();
            if (companyId is null)
                throw new InvalidOperationException("No se encontró la empresa de la sede activa.");

            return await _context.Companies
                .AsNoTracking()
                .Where(company => company.Id == companyId)
                .Select(company => company.InstallmentPaymentsEnabled)
                .FirstOrDefaultAsync();
        }

        public async Task<Sale> SaveSaleAsync(InvoiceRequest request)
        {
            try
            {
                var tenantId = _tenantProvider.GetTenantId();
                await using var transaction = await _context.Database.BeginTransactionAsync();

                Client cliente;

                if (request.ClientDocument == "222222222222")
                {
                    cliente = await _unitOfWork.Clientes.GetFinalCustomer();
                }else
                {
                    cliente = await _unitOfWork.Clientes.GetClientByIdAsync(request.idClient, tenantId);
                }

                if ((cliente == null || cliente.TenantId != tenantId) && request.ClientDocument != "222222222222")
                    throw new Exception("Cliente no encontrado");

                if (request.IsInstallmentSale)
                {
                    if (!await InstallmentPaymentsEnabledAsync())
                        throw new ArgumentException("Los pagos en cuotas no están habilitados para esta empresa.");
                    if (request.ClientDocument == "222222222222" || cliente.numDocumento == "222222222222")
                        throw new ArgumentException("Los pagos en cuotas requieren un cliente registrado.");
                }

                foreach (var item in request.Items)
                {
                    var producto = _productRepository.GetProductById(item.Id ?? throw new Exception("Id no encontrado"));

                    if (producto == null || producto.TenantId != tenantId)
                        throw new Exception($"Producto no encontrado ({item.ProductName})");

                    if (producto.stock < item.Quantity)
                        throw new Exception($"Stock insuficiente para el producto {producto.nombreProducto}");

                    producto.stock -= item.Quantity;

                    _productRepository.Update(producto);
                }

                var discount = request.DiscountPercentage;

                var subtotal = request.Items.Sum(i => i.UnitPrice * i.Quantity);

                var discountAmount = subtotal * (discount / 100m);
                var total = subtotal - discountAmount;
                if (request.IsInstallmentSale)
                    total = Math.Round(total, 2, MidpointRounding.AwayFromZero);

                if (request.IsInstallmentSale
                    && (total <= 0
                        || request.InitialPayment < 0
                        || request.InitialPayment != Math.Round(request.InitialPayment, 2, MidpointRounding.AwayFromZero)
                        || request.InitialPayment >= total
                        || request.InstallmentCount < 1
                        || request.InstallmentCount > 48))
                {
                    throw new ArgumentException("Verifica el abono inicial y registra entre 1 y 48 cuotas mensuales.");
                }

                var productos = request.Items.Select(item =>
                {
                    var lineSubtotal = item.UnitPrice * item.Quantity;
                    var lineDiscount = lineSubtotal * (discount / 100m);

                    return new
                    {
                        Nombre = item.ProductName,
                        Cantidad = item.Quantity,
                        ValorUnitario = item.UnitPrice,
                        Subtotal = lineSubtotal
                    };
                }).ToList();

                var facturaObject = new
                {
                    Subtotal = subtotal,
                    DescuentoPorcentaje = discount,
                    DescuentoTotal = discountAmount,
                    Total = total,
                    Productos = productos
                };

                var jsonFactura = JsonDocument.Parse(JsonConvert.SerializeObject(facturaObject));

                var sale = new Sale
                {
                    IdCliente = cliente.Id,
                    TenantId = tenantId,
                    JsonFactura = jsonFactura,
                    FormaPago = request.PaymentMethod,
                    IdVendedor = _tenantProvider.GetUserId()
                };

                await _unitOfWork.Ventas.AddAsync(sale);
                await _unitOfWork.SaveChangesAsync();

                if (request.IsInstallmentSale)
                {
                    var outstandingBalance = total - request.InitialPayment;
                    var paymentPlan = new SalePaymentPlan
                    {
                        SaleId = sale.IdFactura,
                        TenantId = tenantId,
                        TotalAmount = total,
                        InitialPayment = request.InitialPayment,
                        InitialPaymentMethod = request.InitialPayment > 0 ? request.PaymentMethod : "No aplica",
                        InstallmentCount = request.InstallmentCount,
                        OutstandingBalance = outstandingBalance
                    };
                    _context.SalePaymentPlans.Add(paymentPlan);
                    await _context.SaveChangesAsync();

                    var baseInstallmentAmount = Math.Round(
                        outstandingBalance / request.InstallmentCount,
                        2,
                        MidpointRounding.AwayFromZero);
                    var installments = Enumerable.Range(1, request.InstallmentCount)
                        .Select(number => new SaleInstallment
                        {
                            SalePaymentPlanId = paymentPlan.Id,
                            TenantId = tenantId,
                            InstallmentNumber = number,
                            DueDate = DateTime.Today.AddMonths(number),
                            Amount = number == request.InstallmentCount
                                ? outstandingBalance - (baseInstallmentAmount * (request.InstallmentCount - 1))
                                : baseInstallmentAmount
                        })
                        .ToList();
                    _context.SaleInstallments.AddRange(installments);
                    await _context.SaveChangesAsync();
                }

                await transaction.CommitAsync();
                return sale;
            }
            catch (ArgumentException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new Exception($"Error al guardar la venta: {ex.Message}");
            }
        }
    }
}

