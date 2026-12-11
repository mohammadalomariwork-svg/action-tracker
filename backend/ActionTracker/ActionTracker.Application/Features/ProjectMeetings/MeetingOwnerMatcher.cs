using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ActionTracker.Application.Features.ProjectMeetings;

/// <summary>
/// One person of the project's assignable pool as the owner matcher sees them (WO-2026-14 MM-3): the
/// pool's own values plus every name the application knows for them — the account's names and the HR
/// record's English and Arabic names — and the HR employee numbers of their e-mail.
/// </summary>
public sealed record OwnerPoolPerson(
    string UserId, string UserName, string Email, IReadOnlyList<string> Names, IReadOnlyList<string> EmployeeNumbers);

/// <summary>An attendee of the same minutes: the name and employee number as the minutes write them.</summary>
public sealed record OwnerAttendee(string? Name, string? EmployeeNumber);

/// <summary>How one part of a written owner was matched to the pool.</summary>
public enum OwnerMatchKind
{
    /// <summary>Exactly one person of the pool — pre-selected for the reviewer to confirm (Q8).</summary>
    Match,

    /// <summary>Several people (a shared name), or a part of a name: the reviewer chooses.</summary>
    Candidates,

    /// <summary>Nobody of the pool.</summary>
    None,

    /// <summary>A department, unit or committee, not a person: no match.</summary>
    Department,
}

/// <summary>The outcome for one part of a written owner. <see cref="Users"/> are always people of the pool.</summary>
public sealed record OwnerPartMatch(string Text, OwnerMatchKind Kind, string? MatchedBy, IReadOnlyList<OwnerPoolPerson> Users);

/// <summary>
/// WO-2026-14 MM-3 — matches an owner written in the minutes ("Dr. Ahmed, IT Department", "د. أحمد") to
/// the project's assignable pool. Pure: the caller passes the pool (called once) and the minutes'
/// attendees. The rules:
/// <list type="number">
/// <item>The owner is split on commas, semicolons, "/", "&amp;", "and" and the standalone Arabic "و".</item>
/// <item>A part with an e-mail address matches the pool person with that address, or nobody.</item>
/// <item>Otherwise the name without titles ("Dr.", "Eng.", "Mr.", "Ms.", "Prof." and their Arabic forms) is
/// compared with every name of every pool person, ignoring case, accents, Arabic letter forms, punctuation
/// and spaces: one person → a match; several → candidates (a name two people share is never pre-selected,
/// whatever else the minutes say). A whole name wins over the department rule.</item>
/// <item>A part naming a department, unit, office, team or committee — nobody's whole name — gets no match.</item>
/// <item>Else pool people whose names hold every word of the part are candidates — never pre-selected —
/// unless the attendees of the same minutes settle it: the one attendee the part names stands, by employee
/// number or whole name, for exactly one pool person, and nobody else of the pool fits the part.</item>
/// </list>
/// Nobody outside the pool is ever returned: every user comes from the pool passed in.
/// </summary>
public static partial class MeetingOwnerMatcher
{
    /// <summary>At most this many parts of one owner are matched.</summary>
    public const int MaxParts = 10;

    /// <summary>At most this many candidates are returned for one part.</summary>
    public const int MaxCandidates = 10;

    public const string ByEmail = "email";
    public const string ByName = "name";
    public const string ByAttendee = "attendee";
    public const string ByPartOfName = "partOfName";

    // ── Splitting ───────────────────────────────────────────────────────────

    [GeneratedRegex(@"\s+(?:and|&|و)\s+|[,،;؛/\\&|\n\r]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Separators();

    [GeneratedRegex(@"[A-Za-z0-9._%+'-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex EmailAddress();

    /// <summary>The parts of a written owner, trimmed, empty ones dropped, at most <see cref="MaxParts"/>.</summary>
    public static IReadOnlyList<string> SplitOwners(string? owner)
    {
        if (string.IsNullOrWhiteSpace(owner)) return Array.Empty<string>();
        return Separators().Split(owner)
            .Select(p => p.Trim())
            .Where(p => p.Length > 0 && Normalize(p).Length > 0)
            .Take(MaxParts)
            .ToList();
    }

    // ── Normalising ─────────────────────────────────────────────────────────

    /// <summary>
    /// A name for comparing: lower case; accents and Arabic vowel marks removed; the hamza forms of alef,
    /// waw and ya, alef maqsura and ta marbuta written as their base letters; tatweel removed; every
    /// character that is not a letter or digit a space; runs of spaces one space.
    /// </summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var space = false;
        foreach (var raw in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(raw);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
                continue;                                  // accents, harakat, hamza above / below, madda
            if (raw == 'ـ') continue;                 // tatweel

            var c = raw switch
            {
                'ى' or 'ی' => 'ي',          // alef maqsura, Farsi yeh → yeh
                'ة' => 'ه',                      // ta marbuta → heh
                'ٱ' => 'ا',                      // alef wasla → alef
                'ک' => 'ك',                      // keheh → kaf
                _ => char.ToLowerInvariant(raw),
            };

            if (char.IsLetterOrDigit(c))
            {
                if (space && sb.Length > 0) sb.Append(' ');
                space = false;
                sb.Append(c);
            }
            else
            {
                space = true;
            }
        }
        return sb.ToString();
    }

    /// <summary>The leading titles in their normalised form, longest first ("prof dr" before "prof").</summary>
    private static readonly string[][] Titles = new[]
    {
        // English
        "dr", "doctor", "eng", "engr", "engineer", "mr", "mrs", "ms", "miss", "prof", "professor", "sir",
        "sheikh", "shaikh", "h e", "his excellency", "her excellency", "hh",
        // Arabic (normalised: د. م. أ. أ.د. السيد السيدة الدكتور … سعادة معالي)
        "د", "م", "ا", "ا د",
        "السيد", "السيده",
        "الدكتور", "الدكتوره",
        "المهندس", "المهندسه",
        "الاستاذ", "الاستاذه",
        "الشيخ", "سعاده", "معالي",
        "الفاضل", "الفاضله",
    }.Select(t => t.Split(' ')).OrderByDescending(t => t.Length).ToArray();

    /// <summary>A normalised name without its leading titles (several in a row: "Prof. Dr. …").</summary>
    public static string StripTitles(string normalized)
    {
        var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        bool stripped;
        do
        {
            stripped = false;
            foreach (var title in Titles)
            {
                // A title is only a title when a name follows it.
                if (tokens.Count > title.Length && tokens.Take(title.Length).SequenceEqual(title))
                {
                    tokens.RemoveRange(0, title.Length);
                    stripped = true;
                    break;
                }
            }
        } while (stripped);
        return string.Join(' ', tokens);
    }

    /// <summary>The words that make a part a department, unit, office or committee (normalised).</summary>
    private static readonly HashSet<string> DepartmentWords = new(StringComparer.Ordinal)
    {
        "department", "departments", "dept", "directorate", "division", "unit", "office", "section", "team",
        "committee", "center", "centre", "college", "faculty", "services", "sector", "deanship", "secretariat",
        "اداره",          // إدارة
        "قسم",                      // قسم
        "وحده",                // وحدة
        "مكتب",                // مكتب
        "لجنه",                // لجنة
        "فريق",                // فريق
        "مركز",                // مركز
        "قطاع",                // قطاع
        "كليه",                // كلية
        "شعبه",                // شعبة
        "عماده",          // عمادة
        "الاداره", // الإدارة
        "القسم",          // القسم
    };

    /// <summary>A part that names a department, unit, office or committee rather than a person.</summary>
    public static bool IsDepartment(string normalized) =>
        normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(DepartmentWords.Contains);

    /// <summary>The comparison key of a name: normalised, titles removed, spaces removed ("Al Hammadi" = "Alhammadi").</summary>
    public static string Key(string? name) => StripTitles(Normalize(name)).Replace(" ", string.Empty, StringComparison.Ordinal);

    private static string[] Words(string? name) =>
        StripTitles(Normalize(name)).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // ── Matching ────────────────────────────────────────────────────────────

    /// <summary>Every part of a written owner, matched (see the class summary).</summary>
    public static IReadOnlyList<OwnerPartMatch> Match(
        string? owner, IReadOnlyList<OwnerPoolPerson> pool, IReadOnlyList<OwnerAttendee> attendees) =>
        SplitOwners(owner).Select(part => MatchPart(part, pool, attendees)).ToList();

    /// <summary>The people to pre-select: those of the parts matched to exactly one person, each once.</summary>
    public static IReadOnlyList<string> PreSelected(IEnumerable<OwnerPartMatch> parts) =>
        parts.Where(p => p.Kind == OwnerMatchKind.Match)
            .SelectMany(p => p.Users)
            .Select(u => u.UserId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static OwnerPartMatch MatchPart(string part, IReadOnlyList<OwnerPoolPerson> pool, IReadOnlyList<OwnerAttendee> attendees)
    {
        var text = part.Trim();

        // 1. An e-mail address: the pool person with it, or nobody.
        var email = EmailAddress().Match(text);
        if (email.Success)
        {
            var byEmail = pool.Where(p => string.Equals(p.Email?.Trim(), email.Value, StringComparison.OrdinalIgnoreCase)).ToList();
            return Outcome(text, byEmail, ByEmail, allowMatch: true);
        }

        var key = Key(text);
        if (key.Length == 0)
            return new OwnerPartMatch(text, OwnerMatchKind.None, null, Array.Empty<OwnerPoolPerson>());

        // 2. The name without titles against every name of every pool person — before the department rule, so a
        //    person whose whole name holds a department word ("… Team …") is still found. A name two people share
        //    is never pre-selected, whatever the minutes say.
        var byName = pool.Where(p => p.Names.Any(n => Key(n) == key)).ToList();
        if (byName.Count > 0)
            return Outcome(text, byName, ByName, allowMatch: true);

        // 3. A department, committee or other unit, when it is nobody's whole name: no person.
        if (IsDepartment(Normalize(text)))
            return new OwnerPartMatch(text, OwnerMatchKind.Department, null, Array.Empty<OwnerPoolPerson>());

        // 4. A part of a name: the pool people whose names hold every word of it.
        var words = Words(text);
        var byPart = words.All(w => w.Length < 2)
            ? new List<OwnerPoolPerson>()
            : pool.Where(p => p.Names.Any(n => ContainsAll(Words(n), words))).ToList();

        // 5. The attendees of the same minutes may settle it — only when nobody else of the pool fits the part.
        if (SettledByAttendee(key, words, pool, attendees) is { } settled)
        {
            if (byPart.All(p => string.Equals(p.UserId, settled.UserId, StringComparison.OrdinalIgnoreCase)))
                return new OwnerPartMatch(text, OwnerMatchKind.Match, ByAttendee, new[] { settled });
            byPart.Add(settled);
        }

        // Otherwise candidates, never pre-selected.
        return Outcome(text, byPart, ByPartOfName, allowMatch: false);
    }

    /// <summary>
    /// The pool person the one attendee of the same minutes whom this part names stands for — by the
    /// attendee's employee number (belonging to exactly one pool person), else by their whole name (naming
    /// exactly one). The attendee is found by the whole part, else by every word of it; null unless exactly
    /// one attendee fits and they stand for exactly one person.
    /// </summary>
    private static OwnerPoolPerson? SettledByAttendee(
        string key, string[] words, IReadOnlyList<OwnerPoolPerson> pool, IReadOnlyList<OwnerAttendee> attendees)
    {
        if (attendees.Count == 0) return null;

        var fitting = attendees.Where(a => Key(a.Name) == key).ToList();
        if (fitting.Count == 0 && words.Any(w => w.Length >= 2))
            fitting = attendees.Where(a => ContainsAll(Words(a.Name), words)).ToList();
        if (fitting.Count != 1) return null;

        var attendee = fitting[0];
        var number = attendee.EmployeeNumber?.Trim();
        if (!string.IsNullOrEmpty(number))
        {
            var byNumber = pool
                .Where(p => p.EmployeeNumbers.Any(e => string.Equals(e.Trim(), number, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (byNumber.Count == 1) return byNumber[0];
        }

        var full = Key(attendee.Name);
        if (full.Length == 0) return null;
        var byFull = pool.Where(p => p.Names.Any(n => Key(n) == full)).ToList();
        return byFull.Count == 1 ? byFull[0] : null;
    }

    private static bool ContainsAll(string[] nameWords, string[] partWords) =>
        partWords.Length > 0 && partWords.All(w => nameWords.Contains(w, StringComparer.Ordinal));

    private static OwnerPartMatch Outcome(string text, List<OwnerPoolPerson> people, string by, bool allowMatch) => people.Count switch
    {
        0 => new OwnerPartMatch(text, OwnerMatchKind.None, null, Array.Empty<OwnerPoolPerson>()),
        1 when allowMatch => new OwnerPartMatch(text, OwnerMatchKind.Match, by, people),
        _ => new OwnerPartMatch(text, OwnerMatchKind.Candidates, by, Ordered(people)),
    };

    private static IReadOnlyList<OwnerPoolPerson> Ordered(IEnumerable<OwnerPoolPerson> people) =>
        people.DistinctBy(p => p.UserId, StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p.UserName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.UserId, StringComparer.Ordinal)
            .Take(MaxCandidates)
            .ToList();
}
