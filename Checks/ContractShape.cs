// Minimum test surface only. This file must never be shipped in the API or Bridge.
namespace CyberCore.Domain.Models
{
    public sealed record IncomingRequest(string Type, string FromUrl, string PayloadJson);
    public sealed record AgentRequestResult(bool Handled, string? ResponseJson, string? Error)
    {
        public static AgentRequestResult Ok(string? responseJson = null) => new(true, responseJson, null);
        public static AgentRequestResult Fail(string error) => new(false, null, error);
    }
}
namespace CyberCore.Domain.Abstractions
{
    using CyberCore.Domain.Models;
    public interface IRequestHandler
    {
        Task<AgentRequestResult> HandleRequestAsync(IncomingRequest request, CancellationToken cancellationToken = default);
    }
}
