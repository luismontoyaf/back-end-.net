using System.Globalization;
using System.IO.Compression;
using Core.Interfaces;
using Core.Models;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using QuestPDF.Fluent;

namespace Application.Services
{
    public class InvoiceService
    {
        private readonly IInfoRepository _infoRepository;
        private readonly IUserRepository _userRepository;
        private readonly IInvoiceRepository _invoiceRepository;
        private readonly ISaleRepository _saleRepository;
        private readonly ITenantProvider _tenantProvider;
        private readonly AppDbContext _context;

        private readonly EmailService _emailService;
        private readonly string _imageUploadPath;


        public InvoiceService(IInfoRepository infoRepository, 
            IConfiguration configuration, 
            IInvoiceRepository invoiceRepository,
            IUserRepository userRepository,
            EmailService emailService,
            ISaleRepository saleRepository,
            ITenantProvider tenantProvider,
            AppDbContext context
            )
        {
            _infoRepository = infoRepository;
            _imageUploadPath = configuration["ImageUploadPath"]; // Obtener la ruta desde appsettings.json
            _invoiceRepository = invoiceRepository;
            _userRepository = userRepository;
            _saleRepository = saleRepository;
            _emailService = emailService;
            _tenantProvider = tenantProvider;
            _context = context;

        }

        public async Task<List<Sale>> GetAllInvoicesAsync()
        {
            return await _invoiceRepository.GetAllInvoices();
        }

        public async Task<byte[]> GenerateIndividualInvoice(InvoiceRequest request)
        {
            if (request == null || request.Items == null || !request.Items.Any())
                throw new ArgumentException("Datos inválidos");

            var tenantId = _tenantProvider.GetTenantId();

            var invoice = await _saleRepository.GetInvoiceByInvoiceNumber(request.numInvoice, tenantId);
            if (invoice == null || invoice.TenantId != tenantId)
                throw new UnauthorizedAccessException("Factura no pertenece al tenant");
            var client = await GetInvoiceClientAsync(invoice, tenantId);
            var paymentPlan = await _context.SalePaymentPlans.AsNoTracking()
                .FirstOrDefaultAsync(plan => plan.SaleId == invoice.IdFactura && plan.TenantId == tenantId);

            //string nombreEmpresa = _infoRepository.GetParameterByName("NOMBRE_EMPRESA", tenantId);
            //var datosEmpresaJson = _infoRepository.GetParameterByName("DATOS_BASICOS_EMPRESA", tenantId);

            var company = await _infoRepository.GetCompanyByTenant(tenantId);

            decimal valorIva = decimal.Parse(
                _infoRepository.GetParameterByName("VALOR_IVA", tenantId),
                CultureInfo.InvariantCulture);

            //var datosEmpresaObj = JsonConvert.DeserializeObject<DatosEmpresaWrapper>(datosEmpresaJson);

            var tipoDocumentoMap = new Dictionary<string, string>
                {
                    { "Cédula de Ciudadanía", "CC" },
                    { "Pasaporte", "PA" },
                    { "Tarjeta de Identidad", "TI" },
                    { "Cédula de Extranjería", "CE" }
                };

            string siglasDocumento = tipoDocumentoMap.TryGetValue(client.tipoDocumento, out var codigo)
                ? codigo
                : "ND";

            var companyInfo = new DatosEmpresa
            {
                Nombre = company.nombre,
                Nit = company.nit,
                Direccion = company.direccion,
                Celular = company.celular,
                Correo = company.correo
            };

            var discount = request.DiscountPercentage;

            var subtotal = request.Items.Sum(i => i.UnitPrice * i.Quantity);

            var discountAmount = subtotal * (discount / 100m);

            // Subtotal después del descuento
            var subtotalWithDiscount = subtotal - discountAmount;

            // IVA calculado sobre el subtotal ya descontado
            var totalIva = subtotalWithDiscount * valorIva;

            // Total final
            var total = subtotalWithDiscount;

            var invoiceData = new InvoiceData
            {
                ClientName = $"{client.nombre} {client.apellidos}",
                ClientEmail = client.correo,
                ClientTypeDocument = siglasDocumento,
                ClientDocument = client.numDocumento,
                ClientPhone = client.celular,

                InvoiceNumber = invoice.NumeroFactura,
                PaymentMethod = paymentPlan is null
                    ? request.PaymentMethod
                    : paymentPlan.InitialPayment > 0
                        ? $"Abono inicial ({paymentPlan.InitialPaymentMethod})"
                        : "Venta en cuotas",
                IsInstallmentSale = paymentPlan is not null,
                InitialPayment = paymentPlan?.InitialPayment ?? 0,
                InstallmentCount = paymentPlan?.InstallmentCount ?? 0,
                FinancedBalance = paymentPlan is null
                    ? 0
                    : paymentPlan.TotalAmount - paymentPlan.InitialPayment,

                Items = request.Items.Select(i => new InvoiceItem
                {
                    ProductName = i.ProductName,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice
                }).ToList(),

                SubtotalAmount = subtotal,
                DiscountPercentage = discount,
                DiscountAmount = discountAmount,
                TotalIva = totalIva,
                TotalAmount = paymentPlan?.TotalAmount ?? total
            };

            var document = new InvoiceDocumentService(invoiceData, companyInfo);
            var pdfStream = new MemoryStream();
            document.GeneratePdf(pdfStream);
            pdfStream.Position = 0;

            if (invoiceData.ClientDocument != "222222222222" && request.sendEmail)
            {
                await _emailService.SendInvoiceEmailAsync(
                    invoiceData.ClientEmail,
                    invoiceData.ClientName,
                    companyInfo.Nombre,
                    companyInfo.Correo,
                    pdfStream,
                    invoiceData);
            }

            return pdfStream.ToArray();
        }

        public async Task<byte[]> GenerateZipInvoices(List<InvoiceRequest> requests)
        {
            if (requests == null || !requests.Any())
                throw new ArgumentException("No se proporcionaron facturas");

            var tenantId = _tenantProvider.GetTenantId();

            using var zipStream = new MemoryStream();
            using var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true);

            var company = await _infoRepository.GetCompanyByTenant(tenantId);

            var companyInfo = new DatosEmpresa
            {
                Nombre = company.nombre,
                Nit = company.nit,
                Direccion = company.direccion,
                Celular = company.celular,
                Correo = company.correo
            };

            foreach (var request in requests)
            {
                var invoice = await _saleRepository.GetInvoiceByInvoiceNumber(request.numInvoice, tenantId);
                if (invoice == null || invoice.TenantId != tenantId)
                    throw new UnauthorizedAccessException("Factura no pertenece al tenant");
                var client = await GetInvoiceClientAsync(invoice, tenantId);

                //var datosEmpresaJson = _infoRepository.GetParameterByName("DATOS_BASICOS_EMPRESA", tenantId);
                //var datosEmpresaObj = JsonConvert.DeserializeObject<DatosEmpresaWrapper>(datosEmpresaJson);

                decimal valorIva = decimal.Parse(
                    _infoRepository.GetParameterByName("VALOR_IVA", tenantId),
                    CultureInfo.InvariantCulture);

                //string nombreEmpresa = _infoRepository.GetParameterByName("NOMBRE_EMPRESA", tenantId);

                var tipoDocumentoMap = new Dictionary<string, string>
                {
                    { "Cédula de Ciudadanía", "CC" },
                    { "Pasaporte", "PA" },
                    { "Tarjeta de Identidad", "TI" },
                    { "Cédula de Extranjería", "CE" }
                };

                string siglasDocumento = tipoDocumentoMap.TryGetValue(client.tipoDocumento, out var codigo)
                    ? codigo
                    : "ND";

                var discount = request.DiscountPercentage;

                var subtotal = request.Items.Sum(i => i.UnitPrice * i.Quantity);

                var discountAmount = subtotal * (discount / 100m);

                // Subtotal después del descuento
                var subtotalWithDiscount = subtotal - discountAmount;

                // IVA calculado sobre el subtotal ya descontado
                var totalIva = subtotalWithDiscount * valorIva;

                // Total final
                var total = subtotalWithDiscount;

                var invoiceData = new InvoiceData
                {
                    ClientName = $"{client.nombre} {client.apellidos}",
                    ClientEmail = client.correo,
                    ClientTypeDocument = siglasDocumento,
                    ClientDocument = client.numDocumento,
                    ClientPhone = client.celular,

                    InvoiceNumber = invoice.NumeroFactura,
                    PaymentMethod = request.PaymentMethod,

                    Items = request.Items.Select(i => new InvoiceItem
                    {
                        ProductName = i.ProductName,
                        Quantity = i.Quantity,
                        UnitPrice = i.UnitPrice
                    }).ToList(),

                    SubtotalAmount = subtotal,
                    DiscountPercentage = discount,
                    DiscountAmount = discountAmount,
                    TotalIva = totalIva,
                    TotalAmount = total
                };

                var document = new InvoiceDocumentService(invoiceData, companyInfo);
                var pdfStream = new MemoryStream();
                document.GeneratePdf(pdfStream);
                pdfStream.Position = 0;

                var entry = archive.CreateEntry($"Factura_{invoice.NumeroFactura}_{client.nombre}.pdf");

                using var entryStream = entry.Open();
                await pdfStream.CopyToAsync(entryStream);
            }

            archive.Dispose();
            zipStream.Position = 0;

            return zipStream.ToArray();
        }

        public async Task<List<InvoiceDto>> GetListInvoices()
        {
            var tenantId = _tenantProvider.GetTenantId();

            var invoices = await _invoiceRepository.GetAllInvoices();
            var usuarios = await _userRepository.GetAllClientsAsync();

            var usuarioDict = usuarios
                .Where(u => u.TenantId == tenantId || u.numDocumento == "222222222222")
                .ToDictionary(u => u.Id);

            return invoices.Select(inv =>
            {
                usuarioDict.TryGetValue(inv.IdCliente, out var usuario);

                return new InvoiceDto
                {
                    IdFactura = inv.IdFactura,
                    IdCliente = inv.IdCliente,
                    TenantId = inv.TenantId,
                    NombreCliente = usuario != null ? $"{usuario.nombre} {usuario.apellidos}" : string.Empty,
                    NumeroFactura = inv.NumeroFactura ?? string.Empty,
                    JsonFactura = inv.JsonFactura.RootElement.GetRawText(),
                    FormaPago = inv.FormaPago,
                    FechaCreacion = inv.FechaCreacion ?? DateTime.MinValue
                };
            }).ToList();
        }

        private async Task<Client> GetInvoiceClientAsync(Sale invoice, int tenantId)
        {
            var client = await _userRepository.GetClientByIdAsync(invoice.IdCliente, tenantId);
            if (client is null)
            {
                var finalCustomer = await _userRepository.GetFinalCustomer();
                if (finalCustomer?.Id == invoice.IdCliente)
                    client = finalCustomer;
            }

            if (client is null
                || (client.TenantId != tenantId && client.numDocumento != "222222222222"))
                throw new UnauthorizedAccessException("Cliente de la factura no pertenece al tenant.");

            return client;
        }

    }
}


