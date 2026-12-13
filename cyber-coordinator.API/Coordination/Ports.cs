namespace cyber_coordinator.API.Coordination;

// Internal contracts. Only the trusted host can construct a Session.
public record Session(string Tenant, string Did, IStore Store, ICore Core, IContent Content,
    IRooms Rooms, IOutputs Outputs);
public interface IBindings
{
    ValueTask<Session> Authenticate(HttpContext context, CancellationToken ct);
}
public sealed class Offline : IBindings
{
    public ValueTask<Session> Authenticate(HttpContext context, CancellationToken ct)
        => throw new Fault(503, "Адаптер CyberCore отключён.");
}
public interface IStore
{
    // Detached snapshot. Compare version atomically, -1 means absent.
    Task<Project?> Load(string tenant, Guid id, CancellationToken ct);
    Task<bool> Commit(string tenant, Project project, long expected, CancellationToken ct);
}
public interface ICore
{
    Task<string> CreateAgent(string owner, string title, string key, CancellationToken ct);
    Task<bool> Allowed(string actor, string agent, Op op, CancellationToken ct);
    Task<string> Sign(string did, string text, CancellationToken ct);
    Task<bool> Verify(string did, string text, string signature, CancellationToken ct);
}
public interface IContent
{
    Task<bool> Accessible(string actor, Reference reference, CancellationToken ct);
}
public interface IRooms
{
    Task<string> Create(string agent, string title, string key, CancellationToken ct);
}
public interface IOutputs
{
    Task<string> Endorse(string agent, Delivery item, string signedText, string signature, CancellationToken ct);
    Task<string> Clear(string agent, Delivery item, string signedText, string signature, CancellationToken ct);
}
