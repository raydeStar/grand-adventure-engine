using System.Security.Claims;
using GAE.Dashboard.Api.Security;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GAE.Dashboard.Api.Controllers;

/// <summary>Exposes the feature-flagged campaign independent of the existing gameplay routes.</summary>
[ApiController]
[Route("api/first-contact")]
[Authorize(Policy = DashboardPolicies.UserAccess)]
[ServiceFilter(typeof(FirstContactGate))]
public sealed class FirstContactController(FirstContactStore store, IDashboardAuthService auth, IConfiguration config) : ControllerBase
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private bool Gm => User.IsInRole(DashboardRoles.Admin);

    /// <summary>Lists available campaigns and the current operator's dashboard role.</summary>
    [HttpGet("campaigns")]
    public async Task<IActionResult> Campaigns(CancellationToken ct)
        => Ok(new
        {
            admin = Gm,
            actor = Actor,
            library = config.GetValue<bool>("FirstContact:Library:Enabled"),
            campaigns = await store.CampaignsAsync(Actor, Gm, ct)
        });

    /// <summary>Creates an empty campaign using the existing dashboard administrator policy.</summary>
    [HttpPost("campaigns")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Create(ContactCampaign campaign, CancellationToken ct)
    {
        await store.CreateAsync(campaign, ct);
        return NoContent();
    }

    /// <summary>Allows one dashboard identity to enter the campaign.</summary>
    [HttpPut("{campaign}/members/{actor}")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> AddMember(string campaign, string actor, CancellationToken ct)
    {
        if (!await auth.AccountExistsAsync(actor, ct))
            return NotFound(new { error = "Register this dashboard account before enrolling it." });
        await store.AddMemberAsync(campaign, actor, ct);
        return NoContent();
    }

    /// <summary>Lists source revisions awaiting or already through review.</summary>
    [HttpGet("{campaign}/sources")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Sources(string campaign, CancellationToken ct)
        => Ok(await store.SourcesAsync(campaign, ct));

    /// <summary>Compiles source text and records a draft revision for review.</summary>
    [HttpPost("{campaign}/sources")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Import(string campaign, ContactImport request, CancellationToken ct)
        => Ok(await store.ImportAsync(campaign, request, ct));

    /// <summary>Publishes an explicitly reviewed revision.</summary>
    [HttpPut("{campaign}/sources/{source}/publish/{revision:int}")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Publish(string campaign, string source, int revision, CancellationToken ct)
    {
        await store.PublishAsync(campaign, source, revision, ct);
        return NoContent();
    }

    /// <summary>Finds generated residents that a GM may select for a knowledge grant.</summary>
    [HttpGet("{campaign}/knowledge-npcs")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> KnowledgeNpcs(string campaign, [FromQuery] string? query, CancellationToken ct)
        => Ok(await store.FindKnowledgeNpcsAsync(campaign, query,
            config.GetValue<bool>("FirstContact:Uncharted:Enabled"), ct));

    /// <summary>Grants or revokes a restricted source for a player or NPC.</summary>
    [HttpPut("{campaign}/sources/{source}/grant")]
    [Authorize(Policy = DashboardPolicies.AdminAccess)]
    public async Task<IActionResult> Grant(string campaign, string source, ContactGrant request, CancellationToken ct)
    {
        await store.GrantAsync(campaign, source, request.Kind, request.Subject, request.Granted, ct);
        return NoContent();
    }

    /// <summary>Searches the encyclopedia for the authenticated viewpoint.</summary>
    [HttpGet("{campaign}/encyclopedia")]
    public async Task<IActionResult> Encyclopedia(string campaign, [FromQuery] string? query, CancellationToken ct)
        => Ok(await store.EncyclopediaAsync(campaign, Actor, Gm, query, null, ct));

    /// <summary>Reads what a present NPC can share with the authenticated player.</summary>
    [HttpGet("{campaign}/talk")]
    public async Task<IActionResult> Talk(string campaign, [FromQuery] string npc, CancellationToken ct)
        => Ok(await store.EncyclopediaAsync(campaign, Actor, false, null, npc, ct));

    /// <summary>Returns the current shared location for this player.</summary>
    [HttpGet("{campaign}/look")]
    public async Task<IActionResult> Look(string campaign, CancellationToken ct)
        => Ok(new { location = await store.LookAsync(campaign, Actor, ct) });

    /// <summary>Discovers or revisits a place through the normal campaign entry point.</summary>
    [HttpPost("{campaign}/explore")]
    public async Task<IActionResult> Explore(string campaign, ContactDestination request, CancellationToken ct)
        => Ok(await store.ExploreAsync(campaign, Actor, request.Destination, ct));

    /// <summary>Updates the shared object at the player's current location.</summary>
    [HttpPost("{campaign}/change")]
    public async Task<IActionResult> Change(string campaign, ContactMutation request, CancellationToken ct)
        => Ok(await store.ChangeAsync(campaign, Actor, request, ct));
}

/// <summary>Supplies the destination name or alias selected by the player.</summary>
public sealed record ContactDestination(string Destination);

/// <summary>Specifies the subject and operation of a source-level grant.</summary>
public sealed record ContactGrant(string Kind, string Subject, bool Granted);

/// <summary>Keeps First Contact off by default and requires a same-origin request header for writes.</summary>
public sealed class FirstContactGate(IConfiguration config) : IAsyncActionFilter
{
    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!config.GetValue<bool>("FirstContact:Enabled") ||
            context.Controller is UnchartedController && !config.GetValue<bool>("FirstContact:Uncharted:Enabled") ||
            context.Controller is LibraryController && !config.GetValue<bool>("FirstContact:Library:Enabled"))
        {
            context.Result = new NotFoundResult();
            return;
        }
        var request = context.HttpContext.Request;
        if (!HttpMethods.IsGet(request.Method) && request.Headers["X-GAE-Request"] != "first-contact")
        {
            context.Result = new BadRequestObjectResult(new { error = "First Contact request header is required." });
            return;
        }
        var outcome = await next();
        if (outcome.Exception is FirstContactException rejected)
        {
            outcome.ExceptionHandled = true;
            outcome.Result = new ObjectResult(new { error = rejected.Message }) { StatusCode = rejected.Status };
        }
    }
}
