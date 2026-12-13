using CyberCore.Domain.Abstractions;
using CyberCore.Domain.Models;
using cyber_coordinator.API.Coordination;
using System.Text.Json;

namespace CoordinatorBridge;

// Bound by the host to ONE existing collective per trusted request scope.
// The host verifies transport, sender, payload, audience and replay protection.
public interface IVerifiedRequest
{
    Task<(Session Session, Guid ProjectId, string AgentDid)> Resolve(IncomingRequest request, CancellationToken ct);
}
public sealed class CollectiveHandler(IVerifiedRequest verified, Coordinator service) : IRequestHandler
{
    public async Task<AgentRequestResult> HandleRequestAsync(IncomingRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Type is not ("vtk.command.v1" or "vtk.dossier.v1") ||
           request.PayloadJson is null || request.PayloadJson.Length > 65536)
            return AgentRequestResult.Fail("Неизвестный тип или размер запроса.");
        try
        {
            var (s, id, agent) = await verified.Resolve(request, cancellationToken);
            var project = await s.Store.Load(s.Tenant, id, cancellationToken);
            if (project == null || project.Agent != agent) return AgentRequestResult.Fail("Неверный адресат.");
            if (request.Type == "vtk.dossier.v1")
                return AgentRequestResult.Ok(Wire.Json(await service.Dossier(s, id, cancellationToken)));
            var c = Wire.Read<Command>(request.PayloadJson);
            if (c == null || c.Operation == Op.Create) return AgentRequestResult.Fail("Ожидалась команда проекта.");
            var version = await service.Run(s, id, c, cancellationToken);
            return AgentRequestResult.Ok(Wire.Json(new { version }));
        }
        catch (JsonException) { return AgentRequestResult.Fail("Ошибка формата команды."); }
        catch (Fault f) { return AgentRequestResult.Fail(f.Message); }
        catch (HttpRequestException) { return AgentRequestResult.Fail("Внешняя служба недоступна."); }
    }
}
