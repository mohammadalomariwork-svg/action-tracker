using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActionTracker.Tools.DemoData;

/// <summary>
/// What a load made, written next to the demo settings file (outside the repository): the database, the load
/// day, the demo people (names, e-mails, roles, ids — never a password) and the ids the widget check needs.
/// </summary>
public sealed class DemoManifest
{
    public string Database { get; set; } = string.Empty;
    public string Server { get; set; } = string.Empty;
    public DateTime LoadedAtUtc { get; set; }
    public DateOnly LoadDay { get; set; }
    public Guid OfficeWorkspaceId { get; set; }
    public Guid CheckDepartmentId { get; set; }
    public Guid CheckProjectId { get; set; }
    /// <summary>The project holding the two meetings (the Meetings view, the review screen, "From meeting").</summary>
    public Guid MeetingProjectId { get; set; }
    public List<ManifestUser> Users { get; set; } = [];
    public Dictionary<string, int> Counts { get; set; } = new();
    public string Note { get; set; } = "Demo data only. Passwords are never stored here.";

    public sealed class ManifestUser
    {
        public string Key { get; set; } = string.Empty;
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }

    public DemoUser User(string key)
    {
        var u = Users.Single(x => x.Key == key);
        return new DemoUser(u.Key, u.Name, u.Email, u.Role) { Id = u.Id };
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));

    public static DemoManifest Load(string path) =>
        File.Exists(path)
            ? JsonSerializer.Deserialize<DemoManifest>(File.ReadAllText(path), Options) ?? throw new DemoRefusedException($"{path} cannot be read.")
            : throw new DemoRefusedException($"There is no manifest at {path}: load the demo data first.");
}
