using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.ServiceDefaults.Security;

namespace Payments.Api.Controllers;

public sealed record PaymentDto(Guid Id, decimal Amount, string Currency, string Status);
public sealed record CreatePaymentRequest(decimal Amount, string Currency);

[ApiController, Route("api/payments"), Authorize]
public sealed class PaymentsController : ControllerBase
{
    private static readonly List<PaymentDto> Store =
    [
        new(Guid.Parse("11111111-1111-1111-1111-111111111111"), 100m, "USD", "Completed")
    ];

    [HttpGet, RequirePermission("payments", "read")]
    public ActionResult<IEnumerable<PaymentDto>> GetAll() => Ok(Store);

    [HttpGet("{id:guid}"), RequirePermission("payments", "read")]
    public ActionResult<PaymentDto> Get(Guid id)
    {
        var p = Store.FirstOrDefault(x => x.Id == id);
        return p is null ? NotFound() : Ok(p);
    }

    [HttpPost, RequirePermission("payments", "create")]
    public ActionResult<PaymentDto> Create(CreatePaymentRequest request)
    {
        var p = new PaymentDto(Guid.NewGuid(), request.Amount, request.Currency, "Pending");
        Store.Add(p);
        return CreatedAtAction(nameof(Get), new { id = p.Id }, p);
    }

    [HttpPost("{id:guid}/refund"), RequirePermission("payments", "refund")]
    public IActionResult Refund(Guid id)
    {
        var i = Store.FindIndex(x => x.Id == id);
        if (i < 0) return NotFound();
        Store[i] = Store[i] with { Status = "Refunded" };
        return Ok(Store[i]);
    }
}