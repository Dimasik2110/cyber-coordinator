using System.Net;
using System.Net.Http.Headers;

namespace cyber_coordinator.API.Coordination;

// Only a delegated user JWT for this actor. A service token cannot read private content.
public interface IUserToken
{
    Task<string> ForActor(string actor, CancellationToken ct);
}
public sealed class ContentManager(HttpClient http, IUserToken tokens) : IContent
{
    public async Task<bool> Accessible(string actor, Reference reference, CancellationToken ct)
    {
        if (http.BaseAddress is not { Scheme: "https", AbsolutePath: "/" } ||
            reference.Id == Guid.Empty || reference.Version < 1) return false;
        string path = reference.Kind switch
        {
            Kind.ManifestRef => $"manifests/{reference.Id:D}/versions/{reference.Version}/snapshot",
            Kind.FragmentRef => $"fragments/{reference.Id:D}/versions/{reference.Version}",
            _ => throw new Fault(400, "Неизвестный вид ссылки.")
        };
        var jwt = await tokens.ForActor(actor, ct);
        if (string.IsNullOrWhiteSpace(jwt)) return false;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        return response.StatusCode == HttpStatusCode.OK &&
            response.Content.Headers.ContentType?.MediaType == "application/json";
    }
}
