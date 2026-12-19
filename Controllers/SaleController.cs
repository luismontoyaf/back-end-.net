using Microsoft.AspNetCore.Mvc;
using Core.Models;
using Application.Services;
using Microsoft.AspNetCore.Authorization;


namespace BackendApp.Controllers
{
    [ApiController]
    [Route("api/sale")]
    public class SaleController : ControllerBase
    {
        private readonly SaleService _saleService;
        private readonly InvoiceService _invoiceService;
        private readonly SaleInstallmentService _installmentService;

        public SaleController(
            SaleService saleService,
            InvoiceService invoiceService,
            SaleInstallmentService installmentService)
        {
            _saleService = saleService;
            _invoiceService = invoiceService;
            _installmentService = installmentService;
        }

        [Authorize]
        [HttpGet("installments-enabled")]
        public async Task<ActionResult<InstallmentFeatureDto>> GetInstallmentsEnabled()
        {
            return Ok(new InstallmentFeatureDto { Enabled = await _saleService.InstallmentPaymentsEnabledAsync() });
        }

        [HttpPost("saveSale")]
        public async Task<IActionResult> SaveSale([FromBody] InvoiceRequest request)
        {
            try
            {
                var sale = await _saleService.SaveSaleAsync(request);

                var newRequest = new InvoiceRequest
                {
                    ClientDocument = request.ClientDocument,
                    numInvoice = sale.NumeroFactura,
                    idClient = request.idClient,
                    Items = request.Items,
                    PaymentMethod = request.PaymentMethod,
                    sendEmail = request.sendEmail,
                    DiscountPercentage = request.DiscountPercentage,
                    IsInstallmentSale = request.IsInstallmentSale,
                    InitialPayment = request.InitialPayment,
                    InstallmentCount = request.InstallmentCount
                };

                if (request.ClientDocument != "222222222222")
                {
                    await _invoiceService.GenerateIndividualInvoice(newRequest);
                }

                return Ok(new { message = "Venta guardada correctamente", invoiceNumber = sale.NumeroFactura });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message, inner = ex.InnerException?.Message, detalle = ex.StackTrace });
            }
        }

        [Authorize(Roles = "1,Administrador")]
        [HttpGet("receivables")]
        public async Task<ActionResult<List<ReceivableDto>>> GetReceivables()
        {
            return Ok(await _installmentService.GetOpenReceivablesAsync());
        }

        [Authorize(Roles = "1,Administrador")]
        [HttpPost("installments/{installmentId:int}/payments")]
        public async Task<IActionResult> RecordInstallmentPayment(
            int installmentId,
            [FromBody] RecordInstallmentPaymentRequest request)
        {
            try
            {
                await _installmentService.RecordPaymentAsync(installmentId, request);
                return Ok(new { message = "Pago registrado correctamente." });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }
    }
}

