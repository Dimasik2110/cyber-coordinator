using System.Text.Json;
using System.Text.Json.Serialization;

namespace cyber_coordinator.API.Coordination;

public static class Wire
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    static Wire() => Configure(Options);
    public static void Configure(JsonSerializerOptions o)
    {
        o.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        o.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    }
    public static string Json<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T Read<T>(string text) => JsonSerializer.Deserialize<T>(text, Options)!;
}
public enum Role { Owner, Coordinator, Author, Reviewer, Observer }
public enum Kind { ManifestRef, FragmentRef }
public enum Stage { Todo, Doing, Review, Done }
public enum Op { Create, Invite, Accept, Leave, AssignRole, Milestone, Task, Start, Submit, Review, Propose, Vote, Resolve, Room, Flush }
public record Reference([property: JsonRequired] Kind Kind, Guid Id, int Version);
public record Command(Guid RequestId, [property: JsonRequired] long ExpectedVersion, [property: JsonRequired] Op Operation,
    string? Title = null, string? Goal = null, string? Target = null, Role? Role = null,
    Guid? Related = null, Reference? Reference = null, bool? Yes = null, string? Note = null,
    DateOnly? Due = null, string? Template = null, bool Close = false);
public record WorkItem(string Title, string Assignee, Guid? Milestone, DateOnly? Due,
    Stage Stage = Stage.Todo, Guid? Latest = null);
public record Result(Guid Task, string Author, Reference Reference, bool? Accepted = null,
    string? Reviewer = null, string? Note = null);
public record Proposal(string Title, bool Close, string[] Electorate, Dictionary<string, bool> Votes,
    bool? Approved = null, Guid? ResultId = null);
public record Evidence(string Actor, Command Command, string SignedText, string Signature,
    string? CollectiveSignature);
public record Delivery(string Key, string Type, string? Subject, Result[] Results,
    int Attempts = 0, string? Receipt = null);
public record Project(Guid Id, string Agent, string Owner, string Title, string Goal,
    DateOnly? Due, string Template)
{
    public long Version { get; set; }
    public bool Completed { get; set; }
    public Dictionary<string, Role> Members { get; init; } = new() { [Owner] = Role.Owner };
    public Dictionary<Guid, string> Invitations { get; init; } = [];
    public Dictionary<Guid, WorkItem> Tasks { get; init; } = [];
    public Dictionary<Guid, Result> Results { get; init; } = [];
    public Dictionary<Guid, Proposal> Decisions { get; init; } = [];
    public Dictionary<Guid, string> Rooms { get; init; } = [];
    public Dictionary<Guid, Milestone> Milestones { get; init; } = [];
    public Dictionary<Guid, Evidence> History { get; init; } = [];
    public List<Delivery> Outbox { get; init; } = [];
}
public record Milestone(string Title, DateOnly? Due);
public sealed class Fault(int status, string message) : Exception(message)
{
    public int Status => status;
}
