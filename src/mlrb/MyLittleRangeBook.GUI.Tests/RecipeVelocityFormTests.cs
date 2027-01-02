using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.Tests.Recipes;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    /// <summary>
    ///     Links firearms and records velocities through the recipe screen.
    /// </summary>
    public sealed class RecipeVelocityFormTests : RecipeScreenTestBase
    {
        [AvaloniaFact]
        public Task A_firearm_is_linked_and_unlinked() => RunAsync(async () =>
        {
            await Database.CreateFirearmAsync();
            await Database.CreateFirearmAsync("Other cartridge", RecipeTestDatabase.TwoTwoThree.Id);
            await OpenRecipeAsync();
            Texts().ShouldContain("This recipe is not linked to a firearm.");

            await OpenFormAsync("Link firearm");
            Choices("firearm").ShouldBe(["Tikka"]);
            await ClickAsync("Save");
            Form().ErrorMessage.ShouldBe("A firearm is required.");
            Pick("firearm", "Tikka");
            await SaveAsync();
            ViewModel.Details!.Firearms.ShouldHaveSingleItem().Text.ShouldBe("Tikka");

            await ClickAsync("Link firearm");
            await WaitAsync(() => Dialogs().Length == 1);
            Texts().ShouldContain(text => text.StartsWith("No other firearm is chambered in exactly 6x45mm."));
            await ClickAsync("OK");
            await WaitAsync(() => !Dialogs().Any());

            await ClickAsync("Unlink Tikka");
            await WaitAsync(() => ViewModel.Details is { Firearms.Count: 0 });
            Dialogs().ShouldBeEmpty();
        });

        [AvaloniaFact]
        public Task A_predicted_velocity_is_added_to_the_selected_revision_and_removed_after_asking() => RunAsync(async () =>
        {
            Recipe recipe = await Database.CreateAsync("Varmint");
            await ChangeAsync(writer => writer.ReviseAsync(
                recipe.Id, recipe.Version,
                RecipeTestDatabase.Values with { Details = new RecipeDetails(new(25m, WeightUnit.Grain)) }, null,
                CancellationToken));
            await OpenAsync();
            await SelectAsync("Varmint");
            Find<ComboBox>("RevisionBox").SelectedIndex = 1;

            await OpenFormAsync("Add predicted");
            Form().Explanation!.ShouldStartWith("This is for revision 1.");
            Enter("velocity", "fast");
            await ClickAsync("Save");
            Form().ErrorMessage!.Split(Environment.NewLine).ShouldBe(
            [
                "The velocity must be a number.", "A source is required.", "The barrel length must be greater than zero."
            ]);
            Enter("velocity", "838");
            Choose("velocity unit", "m/s");
            Enter("source", "QuickLOAD");
            Enter("barrel length", "24");
            Enter("Note (optional)", "Estimated start pressure");
            await SaveAsync();

            RecipeVelocity velocity = ViewModel.Details!.Recipe.Velocities.ShouldHaveSingleItem();
            velocity.RevisionNumber.ShouldBe(1);
            velocity.Predicted.ShouldBe(new PredictedVelocity(new(838m, VelocityUnit.MetersPerSecond), "QuickLOAD",
                                                              new(24m, LengthUnit.Inch)) { Note = "Estimated start pressure" });
            ViewModel.Details.SelectedRevision!.Number.ShouldBe(1);

            await OpenFormAsync("Add predicted");
            Suggestions("source").ShouldBe(["QuickLOAD"]);
            await ClickAsync("Cancel");
            await WaitAsync(() => !Dialogs().Any());

            await ClickAsync("Remove velocity 1");
            await ClickAsync("Cancel");
            await WaitAsync(() => !Dialogs().Any());
            ViewModel.Details.Recipe.Velocities.Count.ShouldBe(1);
            await ClickAsync("Remove velocity 1");
            await ClickAsync("Remove");
            await WaitAsync(() => ViewModel.Details?.Recipe.Velocities.Count == 0);
            ViewModel.Details.SelectedRevision!.Number.ShouldBe(1);
        });

        [AvaloniaFact]
        public Task A_range_session_sets_and_locks_the_date_of_an_actual_velocity() => RunAsync(async () =>
        {
            Guid tikka = await Database.CreateFirearmAsync();
            await Database.CreateFirearmAsync("Savage");
            Guid session = await Database.CreateRangeSessionAsync(new DateOnly(2026, 6, 1));
            await OpenRecipeAsync();

            await OpenFormAsync("Add actual");
            Choices("firearm").ShouldBe(["Savage - not linked", "Tikka - not linked"]);
            Input<ComboBox>("firearm").IsFocused.ShouldBeTrue();
            CalendarDatePicker date = Input<CalendarDatePicker>("date");
            date.SelectedDate.ShouldBe(DateTime.Today);
            date.SelectedDate = new DateTime(2026, 5, 20);

            Pick("firearm", "Tikka - not linked");
            Choices("range session").ShouldBe(["None", "2026-06-01, North Range, 5 rounds"]);
            Input<ComboBox>("range session").SelectedIndex.ShouldBe(0);
            TextBox dateText = date.GetVisualDescendants().OfType<TextBox>().Single();
            dateText.Focus().ShouldBeTrue();
            Pick("range session", "2026-06-01, North Range, 5 rounds");
            Dispatcher.UIThread.RunJobs();
            date.SelectedDate.ShouldBe(new DateTime(2026, 6, 1));
            dateText.Text.ShouldBe("2026-06-01");
            date.IsEffectivelyEnabled.ShouldBeFalse();

            Pick("firearm", "Savage - not linked");
            Choices("range session").ShouldBe(["None"]);
            Input<ComboBox>("range session").SelectedIndex.ShouldBe(0);
            date.SelectedDate.ShouldBe(new DateTime(2026, 5, 20));
            date.IsEffectivelyEnabled.ShouldBeTrue();

            Pick("firearm", "Tikka - not linked");
            Pick("range session", "2026-06-01, North Range, 5 rounds");
            Enter("velocity", "2712");
            Enter("standard deviation", "8.2");
            Enter("extreme spread", "24");
            Enter("shot count", "10");
            Enter("altitude", "-50");
            Choose("altitude unit", "m");
            Enter("temperature", "-5");
            Choose("temperature unit", "°C");
            Enter("humidity", "40");
            await SaveAsync();

            Recipe recipe = ViewModel.Details!.Recipe;
            recipe.FirearmIds.ShouldBe([tikka]);
            recipe.Velocities.ShouldHaveSingleItem().Actual.ShouldBe(
                new ActualVelocity(new(2712m, VelocityUnit.FeetPerSecond), tikka)
                {
                    ShotDate          = new DateOnly(2026, 6, 1),
                    ShotCount         = 10,
                    StandardDeviation = 8.2m,
                    ExtremeSpread     = 24m,
                    Altitude          = new(-50m, AltitudeUnit.Meter),
                    Temperature       = new(-5m, TemperatureUnit.Celsius),
                    Humidity          = 40m,
                    RangeSessionId    = session
                });
        });

        [AvaloniaFact]
        public Task A_refused_actual_velocity_shows_every_reason() => RunAsync(async () =>
        {
            await Database.CreateFirearmAsync();
            await OpenRecipeAsync();
            await OpenFormAsync("Add actual");
            Input<CalendarDatePicker>("date").SelectedDate = DateTime.Today.AddDays(2);
            Enter("humidity", "140");
            Enter("shot count", "0");

            await ClickAsync("Save");

            Form().ErrorMessage!.Split(Environment.NewLine).ShouldBe(
            [
                "A firearm is required.", "The velocity must be greater than zero.",
                "The date of an actual velocity can't be in the future.", "The shot count must be at least 1.",
                "The humidity must be from 0 to 100%."
            ]);

            Input<CalendarDatePicker>("date").SelectedDate = null;
            await ClickAsync("Save");
            Form().ErrorMessage!.ShouldContain("A date is required.");
        });

        [AvaloniaFact]
        public Task Reloading_an_actual_velocity_also_reloads_the_firearms() => RunAsync(async () =>
        {
            Guid   tikka  = await Database.CreateFirearmAsync();
            Recipe recipe = await OpenRecipeAsync();
            await OpenFormAsync("Add actual");
            await ChangeAsync(writer => writer.LinkFirearmAsync(recipe.Id, recipe.Version, tikka, CancellationToken));
            await Database.CreateFirearmAsync("Savage");
            Pick("firearm", "Tikka - not linked");
            Enter("velocity", "2712");

            await ClickAsync("Save");
            await ClickAsync("Reload recipe");

            Choices("firearm").ShouldBe(["Tikka", "Savage - not linked"]);
            Input<TextBox>("velocity").Text.ShouldBeNullOrEmpty();
            Form().HasChanges.ShouldBeFalse();
        });

        [AvaloniaFact]
        public Task An_actual_velocity_needs_a_firearm_with_the_same_cartridge() => RunAsync(async () =>
        {
            await OpenRecipeAsync();

            await ClickAsync("Add actual");
            await WaitAsync(() => Dialogs().Length == 1);

            Texts().ShouldContain(text => text.Contains("no firearm is chambered in exactly 6x45mm"));
        });

        [AvaloniaFact]
        public Task An_archived_recipe_has_no_firearm_or_velocity_buttons() => RunAsync(async () =>
        {
            Guid   tikka  = await Database.CreateFirearmAsync();
            Recipe recipe = await Database.CreateAsync("Varmint");
            await ChangeAsync(writer => writer.AddActualVelocityAsync(
                recipe.Id, recipe.Version, new ActualVelocity(new(2700m, VelocityUnit.FeetPerSecond), tikka),
                cancellationToken: CancellationToken));
            await OpenAsync();
            await SelectAsync("Varmint");
            string[] buttons = ["Add predicted", "Add actual", "Remove", "Link firearm", "Unlink"];
            Texts().Intersect(buttons).ShouldBe(buttons, true);

            await ClickAsync("Archive");
            await ClickAsync("Archive");
            await WaitAsync(() => ViewModel.Details is null);
            ViewModel.ShowArchived = true;
            await SelectAsync("Varmint");

            Texts().ShouldContain("2700 ft/s");
            Texts().Intersect(buttons).ShouldBeEmpty();
        });

        async Task<Recipe> OpenRecipeAsync()
        {
            Recipe recipe = await Database.CreateAsync("Varmint");
            await OpenAsync();
            await SelectAsync("Varmint");
            return recipe;
        }

        IEnumerable<string> Choices(string name) =>
            Input<ComboBox>(name).Items.Cast<RecipeChoice>().Select(choice => choice.Text);

        void Pick(string name, string text)
        {
            ComboBox box = Input<ComboBox>(name);
            box.SelectedItem = box.Items.Cast<RecipeChoice>().Single(choice => choice.Text == text);
        }
    }
}
