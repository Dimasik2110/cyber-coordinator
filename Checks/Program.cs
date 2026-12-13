using CoordinatorBridge;
using CyberCore.Domain.Models;
using cyber_coordinator.API.Coordination;
using System.Net;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

var service = new Coordinator();
var host = new Local();
var id = Guid.NewGuid();
const string a = "did:cybercore:owner", b = "did:cybercore:author", x = "did:cybercore:outsider";
Session As(string did) => new("test", did, host, host, host, host, host);
long v = -1;
int count = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"OK {++count}: {name}");
}
async Task Denied(Func<Task> action, int status, string label)
{
    try { await action(); } catch (Fault f) when (f.Status == status) { Check(true, label); return; }
    throw new Exception(label);
}
Command Cmd(Op op) => new(Guid.NewGuid(), v, op);
async Task<Guid> Run(string actor, Command c)
{
    v = await service.Run(As(actor), id, c);
    return c.RequestId;
}
Task<Project> Read() => service.Dossier(As(a), id);
var offline = new ProjectsController(new Offline(), service) { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
Check(await offline.Read(id, default) is ObjectResult { StatusCode: 503 }, "нет привязок — нет доступа");
try { Wire.Read<Command>("""{"operation":"Create","expectedVersion":-1,"actor":"fake"}"""); throw new Exception(); }
catch (JsonException) { Check(true, "подмена DID в JSON отклонена"); }
var create = Cmd(Op.Create) with { Title = "Исследование", Goal = "Подготовить статью" };
await Run(a, create);
Check(v == 0 && (await Read()).Agent != a, "отдельный агент");
Check(await service.Run(As(a), id, create) == 0 && host.Created == 1, "повтор создания");
await Denied(() => service.Dossier(As(x), id), 403, "чужой профиль");
await Denied(() => service.Dossier(As(a) with { Tenant = "other" }, id), 404, "изоляция арендаторов");
var invite = await Run(a, Cmd(Op.Invite) with { Target = b });
await Denied(() => Run(x, Cmd(Op.Accept) with { Related = invite }), 403, "чужое приглашение");
await Run(b, Cmd(Op.Accept) with { Related = invite });
await Run(a, Cmd(Op.AssignRole) with { Target = b, Role = Role.Observer });
await Denied(() => Run(b, Cmd(Op.Propose) with { Title = "Нет" }), 403, "права наблюдателя");
await Run(a, Cmd(Op.AssignRole) with { Target = b, Role = Role.Author });
var room = await Run(a, Cmd(Op.Room) with { Title = "Обсуждение" });
Check((await Read()).Rooms[room] == "test-room", "ссылка на комнату");
var milestone = await Run(a, Cmd(Op.Milestone) with { Title = "План" });
var task = await Run(a, Cmd(Op.Task) with { Target = b, Title = "Написать", Related = milestone });
await Run(b, Cmd(Op.Start) with { Related = task });
var submit = Cmd(Op.Submit) with { Related = task, Reference = new(Kind.ManifestRef, Guid.NewGuid(), 2) };
host.Valid = false;
await Denied(() => Run(b, submit), 403, "неверная подпись");
host.Valid = true;
host.Access = false;
await Denied(() => Run(b, submit), 403, "закрытая версия");
host.Access = true;
await Run(b, submit);
await Denied(() => Run(b, Cmd(Op.Review) with { Yes = true, Related = task, Note = "ок" }), 403, "самопроверка");
await Run(a, Cmd(Op.Review) with { Yes = false, Related = task, Note = "Доработать" });
await Run(b, Cmd(Op.Submit) with { Related = task, Reference = submit.Reference! with { Version = 3 } });
await Run(a, Cmd(Op.Review) with { Yes = true, Related = task, Note = "Принято" });
Check((await Read()).Tasks[task].Stage == Stage.Done, "повторная сдача");
var close = await Run(a, Cmd(Op.Propose) with { Title = "Завершить", Close = true });
await Run(a, Cmd(Op.Vote) with { Related = close, Yes = true });
await Denied(() => Run(a, Cmd(Op.Vote) with { Related = close, Yes = true }), 409, "повтор голоса");
await Denied(() => Run(a, Cmd(Op.Resolve) with { Related = close }), 409, "нет большинства");
var stale = Cmd(Op.Vote) with { Related = close, Yes = false };
await Run(b, Cmd(Op.Vote) with { Related = close, Yes = true });
await Denied(() => Run(b, stale), 409, "устаревшая версия");
host.RejectCommit = true;
await Denied(() => Run(a, Cmd(Op.Resolve) with { Related = close }), 409, "конфликт при записи");
Check(!(await Read()).Completed, "откат конфликта");
host.RejectCommit = false;
var decision = await Run(a, Cmd(Op.Resolve) with { Related = close });
var p = await Read();
Check(p.Completed && p.History[decision].CollectiveSignature != null && p.Outbox.Count == 2 &&
    p.Outbox.All(i => i.Results.Single().Reference.Version == 3), "подпись решения и только принятые версии");
await Run(a, Cmd(Op.Flush));
Check((await Read()).Outbox.Count(i => i.Receipt != null) == 1, "частичный сбой");
await Run(a, Cmd(Op.Flush));
Check((await Read()).Outbox.All(i => i.Receipt != null) && host.Endorsed == 1, "повтор только без квитанции");
var handler = new Stub();
using var client = new HttpClient(handler) { BaseAddress = new Uri("https://example.invalid/") };
var cm = new ContentManager(client, handler);
foreach (var kind in new[] { Kind.ManifestRef, Kind.FragmentRef })
{
    var link = new Reference(kind, id, 5);
    var path = kind == Kind.ManifestRef ? $"/api/v1/manifests/{id}/versions/5/snapshot" : $"/api/v1/fragments/{id}/versions/5";
    Check(await cm.Accessible(b, link, default) && handler.Path == path && handler.Actor == b, kind.ToString());
    handler.Code = HttpStatusCode.Forbidden;
    Check(!await cm.Accessible(b, link, default), "отказ ContentManager");
    handler.Code = HttpStatusCode.OK;
}
var bridge = new CollectiveHandler(new Scope(As(a), id, p.Agent), service);
var readRequest = new IncomingRequest("vtk.dossier.v1", "https://example.invalid", "{}");
Check((await bridge.HandleRequestAsync(readRequest)).Handled, "A2A досье");
var wrong = new CollectiveHandler(new Scope(As(x), id, p.Agent), service);
Check(!(await wrong.HandleRequestAsync(readRequest)).Handled, "FromUrl не заменяет авторизацию");
var wrongAgent = new CollectiveHandler(new Scope(As(a), id, "did:cybercore:other"), service);
Check(!(await wrongAgent.HandleRequestAsync(readRequest)).Handled, "проверка получателя");
Check(!(await bridge.HandleRequestAsync(readRequest with { Type = "ping" })).Handled, "чужая команда");
Check((await bridge.HandleRequestAsync(readRequest with { Type = "vtk.command.v1", PayloadJson = Wire.Json(Cmd(Op.Flush)) })).Handled, "A2A команда");
Console.WriteLine($"Итого {count}. Тестовые сервисы, внешних запросов нет.");

sealed class Stub : HttpMessageHandler, IUserToken
{
    public string? Path, Actor;
    public HttpStatusCode Code = HttpStatusCode.OK;
    public Task<string> ForActor(string actor, CancellationToken ct) { Actor = actor; return Task.FromResult("test"); }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        if (req.Headers.Authorization?.ToString() != "Bearer test" || req.Method != HttpMethod.Get) throw new Exception();
        Path = req.RequestUri!.AbsolutePath;
        return Task.FromResult(new HttpResponseMessage(Code) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
    }
}

// In-process test doubles only. No signing material or data is persisted.
sealed class Local : IStore, ICore, IRooms, IContent, IOutputs
{
    public bool Valid = true, Access = true, RejectCommit;
    public int Created, Endorsed, Cleared;
    readonly Dictionary<(string, Guid), string> db = [];
    readonly Dictionary<string, ECDsa> keys = [];
    public Task<Project?> Load(string t, Guid id, CancellationToken ct)
        => Task.FromResult(db.TryGetValue((t, id), out var json) ? Wire.Read<Project>(json) : null);
    public async Task<bool> Commit(string t, Project p, long expected, CancellationToken ct)
    {
        if (RejectCommit || ((await Load(t, p.Id, ct))?.Version ?? -1) != expected) return false;
        db[(t, p.Id)] = Wire.Json(p);
        return true;
    }
    public Task<string> CreateAgent(string owner, string title, string key, CancellationToken ct)
    {
        Created++;
        return Task.FromResult("did:cybercore:test-collective");
    }
    public Task<bool> Allowed(string actor, string agent, Op op, CancellationToken ct) => Task.FromResult(true);
    public Task<string> Sign(string did, string text, CancellationToken ct)
    {
        if (!keys.ContainsKey(did)) keys[did] = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Task.FromResult(Convert.ToBase64String(keys[did].SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256)));
    }
    public Task<bool> Verify(string did, string text, string proof, CancellationToken ct) =>
        Task.FromResult(Valid && keys[did].VerifyData(Encoding.UTF8.GetBytes(text), Convert.FromBase64String(proof), HashAlgorithmName.SHA256));
    public Task<string> Create(string agent, string title, string key, CancellationToken ct) => Task.FromResult("test-room");
    public Task<bool> Accessible(string actor, Reference reference, CancellationToken ct) => Task.FromResult(Access);
    public Task<string> Endorse(string agent, Delivery item, string text, string signature, CancellationToken ct)
    {
        Endorsed++; return Task.FromResult("ok");
    }
    public Task<string> Clear(string agent, Delivery item, string text, string signature, CancellationToken ct)
    {
        if (++Cleared == 1) throw new HttpRequestException();
        return Task.FromResult("ok");
    }
}

sealed class Scope(Session s, Guid id, string agent) : IVerifiedRequest
{
    public Task<(Session Session, Guid ProjectId, string AgentDid)> Resolve(IncomingRequest request, CancellationToken ct)
        => Task.FromResult((s, id, agent));
}
