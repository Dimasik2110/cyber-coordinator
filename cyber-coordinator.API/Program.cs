using cyber_coordinator.API.Coordination;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCyberCoordinator<Offline>();
var app = builder.Build();
// Liveness only. No user or installation state in this public response.
app.MapGet("/health", () => Results.Ok(new { status = "ok", version = "0.2.0", mode = "offline" }));
app.MapControllers();
app.Run();
