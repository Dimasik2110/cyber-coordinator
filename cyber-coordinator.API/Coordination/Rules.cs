namespace cyber_coordinator.API.Coordination;

internal static class Rules
{
    internal static void Require(bool ok, string reason = "Недостаточно прав.", int status = 403)
    {
        if (!ok) throw new Fault(status, reason);
    }
    internal static string Text(string? value)
        => !string.IsNullOrWhiteSpace(value) && value.Length <= 4000 ? value.Trim()
            : throw new Fault(400, "Проверьте обязательные поля.");
    internal static string Did(string? value)
    {
        var did = Text(value);
        Require(did.StartsWith("did:cybercore:", StringComparison.Ordinal) && did.Length > 14 &&
            !did.Any(char.IsWhiteSpace) && did == value, "Ожидался DID CyberCore.", 400);
        return did;
    }
    static bool Writes(Role role) => role is Role.Author or Role.Owner or Role.Coordinator;
    internal static bool Manages(Role role) => role is Role.Owner or Role.Coordinator;
    internal static void Apply(Project p, string actor, Command c)
    {
        var id = c.RequestId;
        var related = c.Related ?? Guid.Empty;
        Require(!p.Completed, "Проект закрыт.", 409);
        var member = p.Members.TryGetValue(actor, out var role);
        Require(member || c.Operation == Op.Accept);
        var manager = member && Manages(role);
        WorkItem TaskOfActor()
        {
            Require(p.Tasks.TryGetValue(related, out var t) && t.Assignee == actor && Writes(role));
            return t!;
        }
        Proposal Open()
        {
            Require(p.Decisions.TryGetValue(related, out var q) && q.Approved is null, "Нет открытого вопроса.", 409);
            return q!;
        }
        switch (c.Operation)
        {
            case Op.Invite:
                Require(manager);
                var target = Did(c.Target);
                Require(target != p.Agent && !p.Members.ContainsKey(target) && !p.Invitations.ContainsValue(target), "Дублирование участника.", 409);
                p.Invitations.Add(id, target);
                break;
            case Op.Accept:
                Require(!member && p.Invitations.GetValueOrDefault(related) == actor);
                p.Invitations.Remove(related);
                p.Members.Add(actor, Role.Author);
                break;
            case Op.Leave:
                p.Members.Remove(actor);
                break;
            case Op.AssignRole:
                Require(manager);
                var user = Did(c.Target);
                Require(user != p.Owner && p.Members.ContainsKey(user) && c.Role is not (null or Role.Owner));
                Require(actor == p.Owner || (p.Members[user] != Role.Coordinator && c.Role != Role.Coordinator));
                p.Members[user] = c.Role!.Value;
                break;
            case Op.Milestone:
                Require(manager);
                p.Milestones.Add(id, new(Text(c.Title), c.Due));
                break;
            case Op.Task:
                Require(manager);
                var author = Did(c.Target);
                Require(p.Members.TryGetValue(author, out var r) && Writes(r));
                Require(c.Related == null || p.Milestones.ContainsKey(related), "Нет вехи.", 400);
                p.Tasks.Add(id, new(Text(c.Title), author, c.Related, c.Due));
                break;
            case Op.Start:
                var t = TaskOfActor();
                Require(t.Stage == Stage.Todo, "Задача уже начата.", 409);
                p.Tasks[related] = t with { Stage = Stage.Doing };
                break;
            case Op.Submit:
                var task = TaskOfActor();
                Require(task.Stage is Stage.Todo or Stage.Doing && c.Reference is { Version: > 0 } link &&
                    link.Id != Guid.Empty, "Нужна версия артефакта и открытая задача.", 400);
                p.Results.Add(id, new(related, actor, c.Reference!));
                p.Tasks[related] = task with { Stage = Stage.Review, Latest = id };
                break;
            case Op.Review:
                Require(manager || role == Role.Reviewer);
                Require(p.Tasks.TryGetValue(related, out var review) && review.Stage == Stage.Review &&
                    review.Assignee != actor && c.Yes.HasValue);
                var result = review!.Latest!.Value;
                p.Results[result] = p.Results[result] with { Accepted = c.Yes, Reviewer = actor, Note = Text(c.Note) };
                p.Tasks[related] = review with { Stage = c.Yes == true ? Stage.Done : Stage.Doing };
                break;
            case Op.Propose:
                Require(role != Role.Observer);
                Require(c.Related == null || p.Results.ContainsKey(related), "Нет результата.", 400);
                var voters = p.Members.Where(x => x.Value != Role.Observer).Select(x => x.Key).Order(StringComparer.Ordinal).ToArray();
                p.Decisions.Add(id, new(Text(c.Title), c.Close, voters, [], ResultId: c.Related));
                break;
            case Op.Vote:
                var ballot = Open();
                Require(role != Role.Observer && ballot.Electorate.Contains(actor) && c.Yes.HasValue);
                Require(ballot.Votes.TryAdd(actor, c.Yes!.Value), "Голос уже учтён.", 409);
                break;
            case Op.Resolve:
                Require(manager);
                var q = Open();
                int yes = q.Votes.Values.Count(v => v), threshold = q.Electorate.Length / 2 + 1;
                Require(yes >= threshold || q.Votes.Count - yes >= threshold, "Большинство не достигнуто.", 409);
                p.Decisions[related] = q with { Approved = yes >= threshold };
                if (q.Close && yes >= threshold)
                {
                    p.Completed = true;
                    var accepted = p.Results.Values.Where(x => x.Accepted == true).ToArray();
                    foreach (var group in accepted.GroupBy(x => x.Author))
                        p.Outbox.Add(new($"{p.Id}:{id}:wot:{group.Key}", "endorsement", group.Key, group.ToArray()));
                    p.Outbox.Add(new($"{p.Id}:{id}:clearing", "clearing", null, accepted));
                }
                break;
            case Op.Room:
                Require(manager);
                Text(c.Title);
                break;
            default: throw new Fault(400, "Неподдерживаемая операция.");
        }
    }
}
