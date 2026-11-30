using FieldEvents.Api.Auth;
using FieldEvents.Application.Abstractions;
using FieldEvents.Application.Auth;
using FieldEvents.Application.Events;
using FieldEvents.Contracts;
using FieldEvents.Infrastructure.Push;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FieldEvents.Api.Controllers;

// Controllers are thin: map HTTP <-> use case. No business logic here.
// Authorization is declared per endpoint and enforced on the server; the Angular guards are only UX.

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService auth) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await auth.LoginAsync(request, ct);
        return result is null ? Unauthorized() : Ok(result);
    }
}

/// <summary>E2E flow, step 2-3: the Agent forwards a normalized event here.</summary>
[ApiController]
[Route("api/ingest")]
[Authorize(Policy = Policies.Agent)]
public sealed class IngestController(IEventIngestionService ingestion) : ControllerBase
{
    /// <returns>201 when stored, 200 when it is a duplicate that was already stored (idempotent).</returns>
    [HttpPost("events")]
    public async Task<ActionResult<IngestEventResponse>> Ingest(IngestEventRequest request, CancellationToken ct)
    {
        var result = await ingestion.IngestAsync(request, ct);
        return result.Duplicate ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
    }
}

[ApiController]
[Route("api/events")]
[Authorize]
public sealed class EventsController(IEventQueryService queries, IEventCommandService commands) : ControllerBase
{
    /// <summary>Dispatcher: all active events. Technician: only their own (filtered on the server).</summary>
    [HttpGet]
    public Task<IReadOnlyList<EventSummaryDto>> List(CancellationToken ct) =>
        queries.ListForActorAsync(User.ToActor(), ct);

    [HttpGet("{id:guid}")]
    public Task<EventDetailsDto> Get(Guid id, CancellationToken ct) =>
        queries.GetDetailsAsync(id, User.ToActor(), ct);

    /// <summary>Assign, or transfer when already assigned. Works regardless of the technician's connection state.</summary>
    [HttpPost("{id:guid}/assign")]
    [Authorize(Policy = Policies.Dispatcher)]
    public async Task<IActionResult> Assign(Guid id, AssignEventRequest request, CancellationToken ct)
    {
        await commands.AssignAsync(id, request.TechnicianId, User.ToActor(), ct);
        return NoContent();
    }

    /// <summary>Both roles; which transitions each role may perform is decided by the domain state machine.</summary>
    [HttpPost("{id:guid}/status")]
    public async Task<IActionResult> ChangeStatus(Guid id, ChangeStatusRequest request, CancellationToken ct)
    {
        await commands.ChangeStatusAsync(id, request, User.ToActor(), ct);
        return NoContent();
    }

    // ---- SKELETON endpoints (return 501 until implemented) ----

    [HttpPost("{id:guid}/priority")]
    [Authorize(Policy = Policies.Dispatcher)]
    public async Task<IActionResult> ChangePriority(Guid id, ChangePriorityRequest request, CancellationToken ct)
    {
        await commands.ChangePriorityAsync(id, request, User.ToActor(), ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/claim")]
    [Authorize(Policy = Policies.Technician)]
    public async Task<IActionResult> RequestClaim(Guid id, CancellationToken ct)
    {
        await commands.RequestClaimAsync(id, User.ToActor(), ct);
        return Accepted();
    }

    [HttpPost("{id:guid}/comments")]
    [Authorize(Policy = Policies.Technician)]
    public async Task<IActionResult> AddComment(Guid id, AddCommentRequest request, CancellationToken ct)
    {
        await commands.AddCommentAsync(id, request, User.ToActor(), ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/technicians")]
[Authorize(Policy = Policies.Dispatcher)]
public sealed class TechniciansController(IEventQueryService queries) : ControllerBase
{
    /// <summary>Dispatcher dashboard: technicians with live connection state and active event counts.</summary>
    [HttpGet]
    public Task<IReadOnlyList<TechnicianDto>> List(CancellationToken ct) => queries.ListTechniciansAsync(ct);
}

public sealed record PushKeysDto(string P256dh, string Auth);
public sealed record PushSubscriptionDto(string Endpoint, PushKeysDto Keys);

/// <summary>Stores the browser's Web Push subscription for the logged-in user (Mode B).</summary>
[ApiController]
[Route("api/push")]
[Authorize]
public sealed class PushController(IPushSubscriptionRepository subscriptions, VapidKeyProvider keys) : ControllerBase
{
    [HttpGet("vapid-public-key")]
    public IActionResult GetPublicKey() => Ok(new { publicKey = keys.PublicKey });

    [HttpPost("subscriptions")]
    public async Task<IActionResult> Subscribe(PushSubscriptionDto request, CancellationToken ct)
    {
        if (!Uri.TryCreate(request.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps)
            return BadRequest("Push endpoint must be an absolute https URL.");

        await subscriptions.UpsertAsync(User.ToActor().UserId, request.Endpoint, request.Keys.P256dh, request.Keys.Auth, ct);
        return NoContent();
    }

    /// <summary>Called on logout so the next user of this browser does not receive the previous user's notifications.</summary>
    [HttpDelete("subscriptions")]
    public async Task<IActionResult> Unsubscribe([FromQuery] string endpoint, CancellationToken ct)
    {
        await subscriptions.RemoveByEndpointAsync(endpoint, ct);
        return NoContent();
    }
}
