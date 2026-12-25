using Tapdeck.App.ViewModels;

namespace Tapdeck.App.Tests.ViewModels;

public class WarningsViewModelTests
{
    [Fact]
    public void A_new_list_is_empty()
    {
        var warnings = new WarningsViewModel();

        Assert.Empty(warnings.Items);
        Assert.False(warnings.HasWarnings);
    }

    [Fact]
    public void Setting_a_warning_adds_it_and_raises_HasWarnings()
    {
        var warnings = new WarningsViewModel();
        var raised = new List<string?>();
        warnings.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        warnings.Set("a", "First");

        Assert.Equal("First", Assert.Single(warnings.Items).Message);
        Assert.True(warnings.HasWarnings);
        Assert.Contains(nameof(WarningsViewModel.HasWarnings), raised);
    }

    [Fact]
    public void Setting_the_same_key_again_replaces_the_warning_in_place_without_adding_another()
    {
        var warnings = new WarningsViewModel();
        warnings.Set("a", "A1");
        warnings.Set("b", "B1");
        warnings.Set("c", "C1");

        warnings.Set("b", "B2");

        Assert.Equal(["A1", "B2", "C1"], warnings.Items.Select(i => i.Message)); // same place in the list
    }

    [Fact]
    public void Clearing_removes_only_that_warning()
    {
        var warnings = new WarningsViewModel();
        warnings.Set("a", "A");
        warnings.Set("b", "B");

        warnings.Clear("a");

        Assert.Equal("B", Assert.Single(warnings.Items).Message);
        Assert.True(warnings.HasWarnings);
    }

    [Fact]
    public void Clearing_the_last_warning_lowers_HasWarnings()
    {
        var warnings = new WarningsViewModel();
        warnings.Set("a", "A");
        var raised = new List<string?>();
        warnings.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        warnings.Clear("a");

        Assert.False(warnings.HasWarnings);
        Assert.Contains(nameof(WarningsViewModel.HasWarnings), raised);
    }

    [Fact]
    public void Clearing_a_key_that_is_not_there_does_nothing()
    {
        var warnings = new WarningsViewModel();
        warnings.Set("a", "A");

        warnings.Clear("nope");

        Assert.Single(warnings.Items);
    }

    [Fact]
    public void Contains_reports_whether_a_key_is_showing()
    {
        var warnings = new WarningsViewModel();
        warnings.Set("a", "A");

        Assert.True(warnings.Contains("a"));
        Assert.False(warnings.Contains("b"));
    }

    [Fact]
    public async Task An_action_button_runs_its_action()
    {
        var warnings = new WarningsViewModel();
        var ran = 0;
        warnings.Set("a", "A", "Retry", () =>
        {
            ran++;
            return Task.CompletedTask;
        });
        var item = Assert.Single(warnings.Items);

        Assert.True(item.HasAction);
        Assert.Equal("Retry", item.ActionText);
        await item.ActionCommand!.ExecuteAsync(null);

        Assert.Equal(1, ran);
    }

    [Fact]
    public void A_warning_with_no_action_has_no_action_command()
    {
        var warnings = new WarningsViewModel();
        warnings.Set("a", "A");

        var item = Assert.Single(warnings.Items);

        Assert.False(item.HasAction);
        Assert.Null(item.ActionCommand);
        Assert.Null(item.ActionText);
    }

    [Fact]
    public void An_action_needs_both_a_label_and_something_to_run()
    {
        var warnings = new WarningsViewModel();

        Assert.Throws<ArgumentException>(() => warnings.Set("a", "A", actionText: "Retry", action: null));
        Assert.Throws<ArgumentException>(() => warnings.Set("a", "A", actionText: null, action: () => Task.CompletedTask));
    }

    [Fact]
    public void Dismissing_a_warning_removes_it()
    {
        var warnings = new WarningsViewModel();
        warnings.Set("a", "Notice", dismissible: true);
        warnings.Set("b", "Other");
        var item = warnings.Items[0];

        Assert.True(item.IsDismissible);
        item.DismissCommand.Execute(null);

        Assert.Equal("Other", Assert.Single(warnings.Items).Message);
    }

    [Fact]
    public void A_warning_that_is_not_dismissible_says_so()
    {
        var warnings = new WarningsViewModel();
        warnings.Set("a", "Still true");

        Assert.False(Assert.Single(warnings.Items).IsDismissible);
    }

    [Fact]
    public void A_replaced_warning_can_become_dismissible_or_stop_being_so()
    {
        var warnings = new WarningsViewModel();
        warnings.Set("a", "A", dismissible: true);

        warnings.Set("a", "A again");

        Assert.False(Assert.Single(warnings.Items).IsDismissible);
    }

    [Fact]
    public void A_blank_key_or_null_message_is_rejected()
    {
        var warnings = new WarningsViewModel();

        Assert.ThrowsAny<ArgumentException>(() => warnings.Set(" ", "A"));
        Assert.Throws<ArgumentNullException>(() => warnings.Set("a", null!));
    }
}
