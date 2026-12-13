using Microsoft.AspNetCore.Mvc;
namespace cyber_coordinator.API.Coordination;

[ApiController, Route("api/v1/collectives/{id:guid}")]
public sealed class ProjectsController(IBindings bindings, Coordinator service) : ControllerBase
{
    [HttpPost("commands"), RequestSizeLimit(65536)]
    public Task<IActionResult> Execute(Guid id, [FromBody] Command command, CancellationToken ct)
        => Handle(async s => new { version = await service.Run(s, id, command, ct) }, ct);

    [HttpGet("dossier"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> Read(Guid id, CancellationToken ct)
        => Handle(async s => await service.Dossier(s, id, ct), ct);

    async Task<IActionResult> Handle(Func<Session, Task<object>> run, CancellationToken ct)
    {
        try { return Ok(await run(await bindings.Authenticate(HttpContext, ct))); }
        catch (Fault f) { return Problem(statusCode: f.Status, title: f.Message); }
        catch (HttpRequestException) { return Problem(statusCode: 502, title: "Сервис недоступен."); }
    }
}
