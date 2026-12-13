using static cyber_coordinator.API.Coordination.Rules;
namespace cyber_coordinator.API.Coordination;

public sealed class Coordinator
{
    static async Task<string> Sign(Session s, string did, string text, CancellationToken ct)
    {
        var proof = await s.Core.Sign(did, text, ct);
        Require(!string.IsNullOrWhiteSpace(proof) && await s.Core.Verify(did, text, proof, ct),
            "Ядро не подтвердило подпись.", 403);
        return proof;
    }
    public async Task<Project> Dossier(Session s, Guid id, CancellationToken ct = default)
    {
        var p = await s.Store.Load(Text(s.Tenant), id, ct) ?? throw new Fault(404, "Нет проекта.");
        Require(p.Members.ContainsKey(Did(s.Did)));
        return p;
    }
    public async Task<long> Run(Session s, Guid id, Command c, CancellationToken ct = default)
    {
        var tenant = Text(s.Tenant);
        var actor = Did(s.Did);
        Require(id != Guid.Empty && c.RequestId != Guid.Empty, "Нужны идентификаторы.", 400);
        var p = await s.Store.Load(tenant, id, ct);
        if (p != null && p.History.TryGetValue(c.RequestId, out var previous))
        {
            Require(previous.Actor == actor && previous.Command == c, "ID уже использован.", 409);
            return c.ExpectedVersion + 1;
        }
        Require((p?.Version ?? -1) == c.ExpectedVersion, "Обновите версию проекта.", 409);
        var key = Wire.Json(new { tenant, id, c.RequestId, actor, c.Operation });
        if (c.Operation == Op.Create)
        {
            Require(p == null, "Проект существует.", 409);
            var title = Text(c.Title);
            var goal = Text(c.Goal);
            var agent = Did(await s.Core.CreateAgent(actor, title, key, ct));
            Require(agent != actor, "Агенту нужен отдельный DID.", 409);
            p = new(id, agent, actor, title, goal, c.Due, c.Template ?? "custom");
        }
        else
        {
            if (p == null) throw new Fault(404, "Нет проекта.");
            Require(await s.Core.Allowed(actor, p.Agent, c.Operation, ct));
            if (c.Operation == Op.Flush)
                Require(p.Members.TryGetValue(actor, out var role) && Manages(role));
            else Apply(p, actor, c);
            if (c.Operation == Op.Submit) Require(await s.Content.Accessible(actor, c.Reference!, ct),
                "Версия материала недоступна.", 403);
        }
        if (c.Operation == Op.Room)
            p.Rooms.Add(c.RequestId, Text(await s.Rooms.Create(p.Agent, Text(c.Title), key, ct)));
        var text = Wire.Json(new
        {
            tenant,
            id,
            p.Agent,
            actor,
            command = c,
            decision = c.Operation == Op.Resolve ? p.Decisions[c.Related!.Value] : null,
            room = p.Rooms.GetValueOrDefault(c.RequestId)
        });
        var signature = await Sign(s, actor, text, ct);
        var collective = c.Operation == Op.Resolve ? await Sign(s, p.Agent, text, ct) : null;
        if (c.Operation == Op.Flush) await Flush(s, p, ct);
        p.History.Add(c.RequestId, new(actor, c, text, signature, collective));
        p.Version = c.ExpectedVersion + 1;
        Require(await s.Store.Commit(tenant, p, c.ExpectedVersion, ct), "Конкурирующее изменение.", 409);
        return p.Version;
    }
    static async Task Flush(Session s, Project p, CancellationToken ct)
    {
        for (int i = 0; i < p.Outbox.Count; i++)
        {
            var item = p.Outbox[i];
            if (item.Receipt != null) continue;
            var text = Wire.Json(new { s.Tenant, p.Id, p.Agent, item.Key, item.Type, item.Subject, item.Results });
            var proof = await Sign(s, p.Agent, text, ct);
            string? receipt = null;
            try
            {
                receipt = item.Type switch
                {
                    "endorsement" => await s.Outputs.Endorse(p.Agent, item, text, proof, ct),
                    "clearing" => await s.Outputs.Clear(p.Agent, item, text, proof, ct),
                    _ => throw new Fault(409, "Неверный тип сообщения.")
                };
            }
            catch (HttpRequestException) { /* Retry with the same item.Key on a later Flush. */ }
            p.Outbox[i] = item with { Attempts = item.Attempts + 1, Receipt = string.IsNullOrWhiteSpace(receipt) ? null : receipt };
        }
    }
}
