using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit;

/// <summary>
/// WO-2026-12 F-5: <see cref="ActionItemSourceRules"/> on its own — the PUT's "missing keeps" for each field and the
/// rule's own refusal of a date sent together with <c>clearSourceDate</c> (the validator refuses it too, first; the
/// rule must still hold for any caller that skips the validator).
/// </summary>
public class ActionItemSourceRulesTests
{
    private static readonly DateTime Today = new(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

    private static ActionItem Stored() => new()
    {
        Source = ActionSource.Meeting,
        SourceReference = "MoM 03-Nov",
        SourceDate = new DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public void A_put_with_only_the_source_keeps_the_reference_and_the_date()
    {
        var after = ActionItemSourceRules.AfterUpdate(Stored(), new ActionItemUpdateDto { Source = ActionSource.Email }, Today);

        after.Source.Should().Be(ActionSource.Email);
        after.Reference.Should().Be("MoM 03-Nov");
        after.Date.Should().Be(new DateTime(2026, 11, 3));
    }

    [Fact]
    public void A_put_with_only_the_date_keeps_the_source_and_the_reference()
    {
        var after = ActionItemSourceRules.AfterUpdate(Stored(), new ActionItemUpdateDto { SourceDate = new DateTime(2026, 11, 4) }, Today);

        after.Source.Should().Be(ActionSource.Meeting);
        after.Reference.Should().Be("MoM 03-Nov");
        after.Date.Should().Be(new DateTime(2026, 11, 4));
    }

    [Fact]
    public void A_put_with_only_the_reference_keeps_the_source_and_the_date()
    {
        var after = ActionItemSourceRules.AfterUpdate(Stored(), new ActionItemUpdateDto { SourceReference = " Mail 04-Nov " }, Today);

        after.Source.Should().Be(ActionSource.Meeting);
        after.Reference.Should().Be("Mail 04-Nov");
        after.Date.Should().Be(new DateTime(2026, 11, 3));
    }

    [Fact]
    public void The_rule_itself_refuses_a_date_together_with_clearSourceDate()
    {
        var act = () => ActionItemSourceRules.AfterUpdate(Stored(),
            new ActionItemUpdateDto { SourceDate = new DateTime(2026, 11, 4), ClearSourceDate = true }, Today);

        act.Should().Throw<ActionSourceRuleException>().WithMessage(ActionItemSourceRules.DateAndClear);
    }

    [Fact]
    public void An_unchanged_stored_date_after_today_is_not_checked_again_but_a_changed_one_is()
    {
        var item = Stored();
        item.SourceDate = Today.AddDays(3);   // stored before a calendar or clock difference; the rule checks changes only

        ActionItemSourceRules.AfterUpdate(item, new ActionItemUpdateDto { SourceDate = Today.AddDays(3) }, Today)
            .Date.Should().Be(Today.AddDays(3));
        var act = () => ActionItemSourceRules.AfterUpdate(item, new ActionItemUpdateDto { SourceDate = Today.AddDays(2) }, Today);
        act.Should().Throw<ActionSourceRuleException>().WithMessage(ActionItemSourceRules.FutureDateMessage(Today));
    }
}
