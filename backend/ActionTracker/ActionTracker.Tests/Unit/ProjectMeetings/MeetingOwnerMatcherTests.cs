using ActionTracker.Application.Features.ProjectMeetings;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.ProjectMeetings;

/// <summary>
/// WO-2026-14 MM-3 — the owner matcher: English, Arabic and titled names; a shared name is never
/// pre-selected; nobody outside the pool is ever returned; departments get no match; the attendees of the
/// same minutes settle a part of a name only when nobody else of the pool fits it.
/// </summary>
public class MeetingOwnerMatcherTests
{
    private static OwnerPoolPerson P(string id, string userName, string email, string[]? names = null, string[]? numbers = null) =>
        new(id, userName, email, names ?? new[] { userName }, numbers ?? Array.Empty<string>());

    private static readonly OwnerPoolPerson Ahmed =
        P("u-ahmed", "Ahmed Al Mansoori", "ahmed.almansoori@ku.ac.ae", new[] { "Ahmed Al Mansoori", "أحمد المنصوري" }, new[] { "1001" });
    private static readonly OwnerPoolPerson Fatima =
        P("u-fatima", "Fatima Al Hashemi", "fatima.alhashemi@ku.ac.ae", new[] { "Fatima Al Hashemi", "فاطمة الهاشمي" }, new[] { "1002" });
    private static readonly OwnerPoolPerson Omar =
        P("u-omar", "Omar Saeed", "omar.saeed@ku.ac.ae", new[] { "Omar Saeed", "عمر سعيد" }, new[] { "1003" });
    private static readonly OwnerPoolPerson MariamA =
        P("u-mariam-a", "Mariam Ali", "mariam.ali@ku.ac.ae", new[] { "Mariam Ali", "مريم علي" }, new[] { "2001" });
    private static readonly OwnerPoolPerson MariamB =
        P("u-mariam-b", "Mariam Ali", "mariam.ali2@ku.ac.ae", new[] { "Mariam Ali", "مريم علي" }, new[] { "2002" });

    private static readonly OwnerPoolPerson[] Pool = { Ahmed, Fatima, Omar, MariamA, MariamB };
    private static readonly OwnerAttendee[] NoAttendees = Array.Empty<OwnerAttendee>();

    private static OwnerPartMatch One(string owner, IReadOnlyList<OwnerPoolPerson>? pool = null, IReadOnlyList<OwnerAttendee>? attendees = null)
    {
        var parts = MeetingOwnerMatcher.Match(owner, pool ?? Pool, attendees ?? NoAttendees);
        parts.Should().ContainSingle();
        return parts[0];
    }

    private static void ShouldMatch(OwnerPartMatch part, OwnerPoolPerson person, string by)
    {
        part.Kind.Should().Be(OwnerMatchKind.Match);
        part.MatchedBy.Should().Be(by);
        part.Users.Select(u => u.UserId).Should().Equal(person.UserId);
    }

    // ── English ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Ahmed Al Mansoori")]
    [InlineData("ahmed al mansoori")]
    [InlineData("  AHMED   AL  MANSOORI ")]
    [InlineData("Ahmed Al-Mansoori")]
    [InlineData("Ahmed AlMansoori")]
    [InlineData("Áhmed Al Mánsoori")]
    public void An_English_name_matches_ignoring_case_accents_punctuation_and_spaces(string owner) =>
        ShouldMatch(One(owner), Ahmed, MeetingOwnerMatcher.ByName);

    [Theory]
    [InlineData("Dr. Ahmed Al Mansoori")]
    [InlineData("Dr Ahmed Al Mansoori")]
    [InlineData("Eng. Fatima Al Hashemi")]
    [InlineData("Mr. Omar Saeed")]
    [InlineData("Ms. Fatima Al Hashemi")]
    [InlineData("Prof. Dr. Ahmed Al Mansoori")]
    [InlineData("H.E. Omar Saeed")]
    public void Titles_are_ignored(string owner)
    {
        var part = One(owner);
        part.Kind.Should().Be(OwnerMatchKind.Match);
        part.Users.Should().ContainSingle().Which.Should().BeOneOf(Ahmed, Fatima, Omar);
    }

    [Fact]
    public void A_title_alone_is_not_stripped_to_nothing()
    {
        MeetingOwnerMatcher.StripTitles("dr").Should().Be("dr");
        MeetingOwnerMatcher.Key("Dr.").Should().Be("dr");
        One("Dr.").Kind.Should().Be(OwnerMatchKind.None);
    }

    [Fact]
    public void An_e_mail_address_matches_its_pool_person_or_nobody()
    {
        ShouldMatch(One("FATIMA.ALHASHEMI@ku.ac.ae"), Fatima, MeetingOwnerMatcher.ByEmail);
        ShouldMatch(One("Omar <omar.saeed@ku.ac.ae>"), Omar, MeetingOwnerMatcher.ByEmail);

        var outside = One("someone.else@ku.ac.ae");
        outside.Kind.Should().Be(OwnerMatchKind.None);
        outside.Users.Should().BeEmpty();
    }

    [Fact]
    public void An_e_mail_address_with_a_plus_stays_one_part()
    {
        var plus = P("u-plus", "Plus Person", "plus+tag@ku.ac.ae");
        ShouldMatch(One("plus+tag@ku.ac.ae", new[] { plus }), plus, MeetingOwnerMatcher.ByEmail);
    }

    // ── Arabic ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("أحمد المنصوري")]
    [InlineData("احمد المنصوري")]                 // alef without hamza
    [InlineData("إحمد المنصوري")]                 // hamza below
    [InlineData("أَحْمَد المَنْصُورِي")]            // with harakat
    [InlineData("أحمـــد المنصوري")]              // tatweel
    [InlineData("د. أحمد المنصوري")]              // د. title
    [InlineData("الدكتور أحمد المنصوري")]         // الدكتور title
    [InlineData("المهندس أحمد المنصوري")]         // المهندس title
    [InlineData("أ.د. أحمد المنصوري")]            // أ.د. title
    [InlineData("سعادة أحمد المنصوري")]           // سعادة title
    public void An_Arabic_name_matches_ignoring_hamza_harakat_tatweel_and_titles(string owner) =>
        ShouldMatch(One(owner), Ahmed, MeetingOwnerMatcher.ByName);

    [Theory]
    [InlineData("فاطمة الهاشمي")]
    [InlineData("فاطمه الهاشمي")]                 // ta marbuta written as heh
    [InlineData("السيدة فاطمة الهاشمي")]
    public void Ta_marbuta_and_its_heh_form_are_the_same(string owner) =>
        ShouldMatch(One(owner), Fatima, MeetingOwnerMatcher.ByName);

    [Fact]
    public void Alef_maqsura_and_yeh_are_the_same()
    {
        var mustafa = P("u-mustafa", "Mustafa Issa", "m.issa@ku.ac.ae", new[] { "مصطفى عيسى" });
        ShouldMatch(One("مصطفي عيسي", new[] { mustafa }), mustafa, MeetingOwnerMatcher.ByName);
    }

    // ── Several owners in one ────────────────────────────────────────────────

    [Fact]
    public void The_owner_is_split_on_commas_and_slashes_semicolons_and_and()
    {
        MeetingOwnerMatcher.SplitOwners("Ahmed Al Mansoori, Fatima Al Hashemi / Omar Saeed; Mariam Ali and IT Department")
            .Should().Equal("Ahmed Al Mansoori", "Fatima Al Hashemi", "Omar Saeed", "Mariam Ali", "IT Department");
        MeetingOwnerMatcher.SplitOwners("أحمد المنصوري و فاطمة الهاشمي، عمر سعيد")
            .Should().Equal("أحمد المنصوري", "فاطمة الهاشمي", "عمر سعيد");
        MeetingOwnerMatcher.SplitOwners("Ahmed & Omar").Should().Equal("Ahmed", "Omar");
        MeetingOwnerMatcher.SplitOwners(" , ; ").Should().BeEmpty();
        MeetingOwnerMatcher.SplitOwners(null).Should().BeEmpty();
    }

    [Fact]
    public void A_name_holding_and_inside_a_word_is_not_split()
    {
        MeetingOwnerMatcher.SplitOwners("Sandra Anderson").Should().Equal("Sandra Anderson");
        MeetingOwnerMatcher.SplitOwners("وليد وائل").Should().Equal("وليد وائل");
    }

    [Fact]
    public void Every_part_is_matched_and_only_single_matches_are_pre_selected()
    {
        var parts = MeetingOwnerMatcher.Match("Dr. Ahmed Al Mansoori, Mariam Ali, IT Department, Nobody Known", Pool, NoAttendees);
        parts.Select(p => p.Kind).Should().Equal(
            OwnerMatchKind.Match, OwnerMatchKind.Candidates, OwnerMatchKind.Department, OwnerMatchKind.None);
        MeetingOwnerMatcher.PreSelected(parts).Should().Equal(Ahmed.UserId);
    }

    [Fact]
    public void At_most_ten_parts_are_matched()
    {
        var owner = string.Join(", ", Enumerable.Range(1, 15).Select(i => $"Person {i}"));
        MeetingOwnerMatcher.Match(owner, Pool, NoAttendees).Should().HaveCount(MeetingOwnerMatcher.MaxParts);
    }

    // ── A shared name is never pre-selected ──────────────────────────────────

    [Theory]
    [InlineData("Mariam Ali")]
    [InlineData("Ms. Mariam Ali")]
    [InlineData("مريم علي")]
    [InlineData("السيدة مريم علي")]
    public void Two_people_with_the_same_name_are_candidates_never_a_match(string owner)
    {
        var part = One(owner);
        part.Kind.Should().Be(OwnerMatchKind.Candidates);
        part.Users.Select(u => u.UserId).Should().BeEquivalentTo(new[] { MariamA.UserId, MariamB.UserId });
        MeetingOwnerMatcher.PreSelected(new[] { part }).Should().BeEmpty();
    }

    [Fact]
    public void A_shared_name_stays_unsettled_even_when_one_attendee_of_that_name_has_an_employee_number()
    {
        var attendees = new[] { new OwnerAttendee("Mariam Ali", "2001") };
        var part = One("Mariam Ali", attendees: attendees);
        part.Kind.Should().Be(OwnerMatchKind.Candidates);
        MeetingOwnerMatcher.PreSelected(new[] { part }).Should().BeEmpty();
    }

    [Fact]
    public void A_part_of_a_name_two_people_share_is_candidates_even_with_an_attendee()
    {
        // "Mariam" fits both; the attendee list names one Mariam — still the reviewer's choice.
        var part = One("Mariam", attendees: new[] { new OwnerAttendee("Mariam Ali", "2001") });
        part.Kind.Should().Be(OwnerMatchKind.Candidates);
        part.Users.Select(u => u.UserId).Should().BeEquivalentTo(new[] { MariamA.UserId, MariamB.UserId });
    }

    // ── Part of a name; attendees ────────────────────────────────────────────

    [Fact]
    public void A_part_of_a_name_gives_candidates_never_a_match()
    {
        var part = One("Dr. Ahmed");
        part.Kind.Should().Be(OwnerMatchKind.Candidates);
        part.MatchedBy.Should().Be(MeetingOwnerMatcher.ByPartOfName);
        part.Users.Should().Equal(Ahmed);
        MeetingOwnerMatcher.PreSelected(new[] { part }).Should().BeEmpty();

        One("المنصوري").Users.Should().Equal(Ahmed);
    }

    [Fact]
    public void The_one_attendee_of_that_name_settles_a_part_of_a_name_by_employee_number()
    {
        var attendees = new[] { new OwnerAttendee("Dr. Ahmed Khalid Al Mansoori", "1001"), new OwnerAttendee("Omar Saeed", "1003") };
        ShouldMatch(One("Dr. Ahmed", attendees: attendees), Ahmed, MeetingOwnerMatcher.ByAttendee);
        ShouldMatch(One("د. أحمد", attendees: new[] { new OwnerAttendee("أحمد خالد المنصوري", "1001") }), Ahmed, MeetingOwnerMatcher.ByAttendee);
    }

    [Fact]
    public void The_one_attendee_of_that_name_settles_it_by_their_whole_name()
    {
        var attendees = new[] { new OwnerAttendee("Fatima Al Hashemi", null) };
        ShouldMatch(One("Fatima", attendees: attendees), Fatima, MeetingOwnerMatcher.ByAttendee);
    }

    [Fact]
    public void Attendees_settle_nothing_when_two_attendees_fit_or_the_number_is_nobody_s()
    {
        var two = new[] { new OwnerAttendee("Ahmed Al Mansoori", "1001"), new OwnerAttendee("Ahmed Rashid", "9999") };
        One("Ahmed", attendees: two).Kind.Should().Be(OwnerMatchKind.Candidates);

        var unknown = new[] { new OwnerAttendee("Khalid Nasser", "9999") };
        One("Khalid", attendees: unknown).Kind.Should().Be(OwnerMatchKind.None);
    }

    [Fact]
    public void An_attendee_who_stands_for_someone_else_than_the_part_s_candidates_makes_more_candidates_not_a_match()
    {
        // "Omar" fits Omar Saeed; the one attendee "Omar" has Ahmed's number (a slip in the minutes).
        var part = One("Omar", attendees: new[] { new OwnerAttendee("Omar", "1001") });
        part.Kind.Should().Be(OwnerMatchKind.Candidates);
        part.Users.Select(u => u.UserId).Should().BeEquivalentTo(new[] { Omar.UserId, Ahmed.UserId });
    }

    [Fact]
    public void An_employee_number_two_pool_people_share_settles_nothing()
    {
        // Only Khalid fits "Khalid"; the one attendee who fits carries a number two pool people share (a slip in the
        // records) — so nobody is pre-selected and nobody else is offered, whichever of the two the pool lists first.
        var khalid = P("u-khalid", "Khalid Nasser", "khalid.nasser@ku.ac.ae", numbers: new[] { "3001" });
        var sara = P("u-sara", "Sara Hamad", "sara.hamad@ku.ac.ae", numbers: new[] { "3001" });
        var attendees = new[] { new OwnerAttendee("Khalid Ali", "3001") };
        foreach (var pool in new[] { new[] { khalid, sara }, new[] { sara, khalid } })
        {
            var part = One("Khalid", pool, attendees);
            part.Kind.Should().Be(OwnerMatchKind.Candidates);
            part.Users.Select(u => u.UserId).Should().Equal(khalid.UserId);
            MeetingOwnerMatcher.PreSelected(new[] { part }).Should().BeEmpty();
        }
    }

    // ── Departments; nobody outside the pool ─────────────────────────────────

    // The account names of the live check (2026-12-11): "team" is a department word.
    private static readonly OwnerPoolPerson TestTeamMember = P("u-test-team", "TEST — team member", "test.teammember@test.invalid");
    private static readonly OwnerPoolPerson TestViewer = P("u-test-viewer", "TEST — F-1 viewer", "test.f1.viewer@test.invalid");
    private static readonly OwnerPoolPerson[] PoolWithTeam = Pool.Append(TestTeamMember).Append(TestViewer).ToArray();

    [Theory]
    [InlineData("TEST team member", MeetingOwnerMatcher.ByName)]
    [InlineData("TEST — team member", MeetingOwnerMatcher.ByName)]
    [InlineData("test team member", MeetingOwnerMatcher.ByName)]
    [InlineData("Dr. TEST team member", MeetingOwnerMatcher.ByName)]
    [InlineData("test.teammember@test.invalid", MeetingOwnerMatcher.ByEmail)]
    [InlineData("TEST team member <test.teammember@test.invalid>", MeetingOwnerMatcher.ByEmail)]
    public void A_whole_name_or_e_mail_in_the_pool_wins_over_the_department_words(string owner, string by) =>
        ShouldMatch(One(owner, PoolWithTeam), TestTeamMember, by);

    [Fact]
    public void Two_owners_one_of_them_named_with_a_department_word_are_both_pre_selected()
    {
        var parts = MeetingOwnerMatcher.Match("TEST team member, TEST F-1 viewer", PoolWithTeam, NoAttendees);
        parts.Select(p => p.Kind).Should().Equal(OwnerMatchKind.Match, OwnerMatchKind.Match);
        MeetingOwnerMatcher.PreSelected(parts).Should().Equal(TestTeamMember.UserId, TestViewer.UserId);
    }

    [Theory]
    [InlineData("Team")]
    [InlineData("Team member")]
    [InlineData("IT Team")]
    [InlineData("IT Department")]
    [InlineData("Project Management Office")]
    [InlineData("Steering Committee")]
    [InlineData("فريق المشروع")]
    [InlineData("إدارة تقنية المعلومات")]
    [InlineData("it.department@ku.ac.ae")]
    public void A_real_department_name_stays_without_a_match_when_pool_names_share_its_words(string owner)
    {
        // "Team" and "Team member" are words of TEST — team member's name, yet nobody's whole name: no person
        // and no candidates; an unknown address is nobody's either.
        var part = One(owner, PoolWithTeam);
        part.Kind.Should().BeOneOf(OwnerMatchKind.Department, OwnerMatchKind.None);
        part.Users.Should().BeEmpty();
        if (!owner.Contains('@')) part.Kind.Should().Be(OwnerMatchKind.Department);
    }


    [Theory]
    [InlineData("IT Department")]
    [InlineData("Digital Services")]
    [InlineData("Procurement Office")]
    [InlineData("Steering Committee")]
    [InlineData("إدارة تقنية المعلومات")]
    [InlineData("قسم المشتريات")]
    [InlineData("لجنة التحول الرقمي")]
    public void A_department_gets_no_match(string owner)
    {
        var part = One(owner);
        part.Kind.Should().Be(OwnerMatchKind.Department);
        part.Users.Should().BeEmpty();
    }

    [Fact]
    public void Nobody_outside_the_pool_is_ever_returned()
    {
        // The attendee list names someone who is not in the pool, with an employee number: nothing.
        var attendees = new[] { new OwnerAttendee("Salem Rashid", "7777") };
        var owners = new[]
        {
            "Salem Rashid", "Dr. Salem", "salem.rashid@ku.ac.ae", "سالم راشد", "Ahmed, Salem Rashid / Mariam Ali", "Al", "علي",
        };
        var ids = Pool.Select(p => p.UserId).ToHashSet();
        foreach (var owner in owners)
            foreach (var part in MeetingOwnerMatcher.Match(owner, Pool, attendees))
                part.Users.Where(u => !ids.Contains(u.UserId)).Should().BeEmpty(owner);

        One("Salem Rashid", attendees: attendees).Kind.Should().Be(OwnerMatchKind.None);
        MeetingOwnerMatcher.Match("Ahmed Al Mansoori", Array.Empty<OwnerPoolPerson>(), attendees)
            .Should().ContainSingle().Which.Kind.Should().Be(OwnerMatchKind.None);
    }

    [Fact]
    public void Short_fragments_do_not_make_candidates()
    {
        One("A").Kind.Should().Be(OwnerMatchKind.None);
        One("م").Kind.Should().Be(OwnerMatchKind.None);
    }

    [Fact]
    public void At_most_ten_candidates_ordered_by_name()
    {
        var many = Enumerable.Range(1, 14).Select(i => P($"u-{i:00}", $"Sara {(char)('Z' - i)}", $"s{i}@ku.ac.ae")).ToList();
        var part = One("Sara", many);
        part.Kind.Should().Be(OwnerMatchKind.Candidates);
        part.Users.Should().HaveCount(MeetingOwnerMatcher.MaxCandidates);
        part.Users.Select(u => u.UserName).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
    }

    // ── Normalising ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("  Hello,   World!! ", "hello world")]
    [InlineData("Zoë-Ann", "zoe ann")]
    [InlineData("أَحْمَد", "احمد")]
    [InlineData("مؤسسة", "موسسه")]
    [InlineData("ـــ", "")]
    [InlineData(null, "")]
    public void Normalize(string? input, string expected) =>
        MeetingOwnerMatcher.Normalize(input).Should().Be(expected);
}
