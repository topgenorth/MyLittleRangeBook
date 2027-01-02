using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.Tests.Recipes;
using SharedControls.Controls;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    /// <summary>
    ///     Creates and changes recipes through the buttons and forms of the recipe screen.
    /// </summary>
    public sealed class RecipeFormTests : RecipeScreenTestBase
    {
        [AvaloniaFact]
        public Task A_new_recipe_is_saved_and_shown_even_if_the_filters_would_hide_it() => RunAsync(async () =>
        {
            Database.Cartridges[1] = RecipeTestDatabase.TwoTwoThree with { CommonName = "Two two three" };
            await Database.CreateAsync("Varmint");
            await OpenAsync();
            Find<TextBox>("SearchBox").Text = "varmint";

            await OpenFormAsync("New recipe");
            Enter("Cartridge", "two TWO three");
            Enter("recipe name", " Plinker ");
            EnterProducts();
            Enter("charge weight", "1.55");
            Choose("charge weight unit", "g");
            Enter("COAL", "57.4");
            Choose("COAL unit", "mm");
            Enter("case capacity", "30.5");
            Enter("UniqueTek setting", "42");
            Enter("headstamp", "LC");
            Enter("Note (optional)", "For the range");
            await SaveAsync();

            Rows().ShouldBe(["[223 Remington]", "Plinker", "[6x45mm]", "Varmint"]);
            ViewModel.FilterString.ShouldBeNull();
            Recipe recipe = ViewModel.Details!.Recipe;
            recipe.Name.ShouldBe("Plinker");
            recipe.CartridgeId.ShouldBe(RecipeTestDatabase.TwoTwoThree.Id);
            recipe.Notes.ShouldHaveSingleItem().Content.ShouldBe("For the range");
            recipe.CurrentRevision.Values.ShouldBe(new RecipeValues(
                new RecipeComponents(new ProjectileProduct("Berger", "FB", new(52m, WeightUnit.Grain)),
                                     new PowderProduct("Hodgdon", "H335"), new PrimerProduct("CCI", "400")),
                new RecipeDetails(new(1.55m, WeightUnit.Gram))
                {
                    Coal             = new(57.4m, LengthUnit.Millimeter),
                    CaseCapacity     = new(30.5m, CaseCapacityUnit.GrainsOfWater),
                    UniqueTekSetting = 42,
                    Headstamp        = "LC"
                }));
        });

        [AvaloniaFact]
        public Task The_cartridge_that_the_list_shows_is_chosen_for_a_new_recipe() => RunAsync(async () =>
        {
            await Database.CreateAsync("Varmint");
            await OpenAsync();
            Find<ComboBox>("CartridgeBox").SelectedIndex = 1;

            await OpenFormAsync("New recipe");

            AutoCompleteBox picker = Input<AutoCompleteBox>("Cartridge");
            picker.Text.ShouldBe("6x45mm");
            picker.ItemsSource!.Cast<object>().ShouldBe([RecipeTestDatabase.TwoTwoThree, RecipeTestDatabase.SixByFortyFive]);
        });

        [AvaloniaFact]
        public Task A_refused_save_keeps_the_form_and_shows_every_reason() => RunAsync(async () =>
        {
            await OpenAsync();
            await OpenFormAsync("New recipe");
            Enter("projectile make", "Berger");
            Enter("charge weight", "1,000");
            Enter("UniqueTek setting", "4.5");

            await ClickAsync("Save");

            string error = Form().ErrorMessage!;
            foreach (string reason in new[]
                     {
                         "The charge weight must be a number.", "The UniqueTek setting must be a whole number.",
                         "A recipe name is required.", "A cartridge is required.", "A projectile model is required.",
                         "The projectile weight must be greater than zero.", "A powder make is required."
                     })
            {
                error.ShouldContain(reason);
            }

            error.ShouldNotContain("The charge weight must be greater than zero.");
            Texts().ShouldContain(error);
            Input<AutoCompleteBox>("projectile make").Text.ShouldBe("Berger");
            Input<TextBox>("charge weight").Text.ShouldBe("1,000");

            Enter("Cartridge", "Retired cartridge");
            await ClickAsync("Save");
            Form().ErrorMessage!.ShouldContain("'Retired cartridge' is not the name of exactly one cartridge.");
            (await Database.ReadAsync(reader => reader.ListAsync(true, CancellationToken))).Value.ShouldBeEmpty();
        });

        [AvaloniaFact]
        public Task Revise_locks_the_products_and_keeps_the_units() => RunAsync(async () =>
        {
            Recipe recipe = await Database.CreateAsync("Varmint");
            RecipeDetails metric = new(new(1.575m, WeightUnit.Gram)) { Coal = new(57.40m, LengthUnit.Millimeter) };
            await ChangeAsync(writer => writer.ReviseAsync(
                recipe.Id, recipe.Version, RecipeTestDatabase.Values with { Details = metric }, null, CancellationToken));
            await OpenAsync();
            await SelectAsync("Varmint");

            await OpenFormAsync("Revise");
            foreach (string product in new[]
                     {
                         "projectile make", "projectile model", "powder make", "powder type", "primer make", "primer type"
                     })
            {
                Input<AutoCompleteBox>(product).IsEffectivelyEnabled.ShouldBeFalse(product);
            }

            Input<TextBox>("projectile weight").IsEffectivelyEnabled.ShouldBeFalse();
            Input<ComboBox>("charge weight unit").SelectedItem.ShouldBe("g");
            Input<ComboBox>("COAL unit").SelectedItem.ShouldBe("mm");
            Input<TextBox>("COAL").Text.ShouldBe("57.40");

            await ClickAsync("Save");
            Form().ErrorMessage.ShouldBe("Nothing was changed, so there is nothing to save.");

            Enter("charge weight", "1.6");
            Enter("COAL", "");
            Enter("Reason (optional)", "Ladder test");
            await SaveAsync();

            RecipeRevision revision = ViewModel.Details!.Recipe.CurrentRevision;
            revision.Number.ShouldBe(3);
            revision.Reason.ShouldBe("Ladder test");
            revision.Values.Details.ShouldBe(new RecipeDetails(new(1.6m, WeightUnit.Gram)));
            revision.Values.Components.ShouldBe(RecipeTestDatabase.Values.Components);
            ViewModel.Details.SelectedRevision!.Number.ShouldBe(3);
        });

        [AvaloniaFact]
        public Task Correct_replaces_the_current_values() => RunAsync(async () =>
        {
            await Database.CreateAsync("Varmint");
            await OpenAsync();
            await SelectAsync("Varmint");

            await OpenFormAsync("Correct");
            Form().Explanation!.ShouldStartWith("This replaces the values of revision 1.");
            Enter("primer type", "450");
            await SaveAsync();

            RecipeRevision revision = ViewModel.Details!.Recipe.Revisions.ShouldHaveSingleItem();
            revision.Values.Components.Primer.ShouldBe(new PrimerProduct("CCI", "450"));
            revision.CorrectedUtc.ShouldNotBeNull();
        });

        [AvaloniaFact]
        public Task A_variant_can_start_from_an_older_revision_of_an_archived_recipe() => RunAsync(async () =>
        {
            Recipe recipe = await Database.CreateAsync("Varmint");
            await ChangeAsync(writer => writer.ReviseAsync(
                recipe.Id, recipe.Version,
                RecipeTestDatabase.Values with { Details = new RecipeDetails(new(25m, WeightUnit.Grain)) }, null,
                CancellationToken));
            recipe = await FindAsync("Varmint");
            await ChangeAsync(writer => writer.ArchiveAsync(recipe.Id, recipe.Version, CancellationToken));
            await OpenAsync();
            ViewModel.ShowArchived = true;
            await SelectAsync("Varmint");
            Buttons().ShouldBe(["Create variant", "Restore"]);
            Find<ComboBox>("RevisionBox").SelectedIndex = 1;

            await OpenFormAsync("Create variant");
            Input<TextBox>("charge weight").Text.ShouldBe("24.3");
            await ClickAsync("Save");
            Form().ErrorMessage!.ShouldContain("A recipe name is required.");
            Form().ErrorMessage!.ShouldContain("A variant needs a different projectile, powder, or primer than revision 1");

            Enter("recipe name", "Magnum primer");
            Enter("primer type", "450");
            await SaveAsync();

            Recipe variant = ViewModel.Details!.Recipe;
            variant.Name.ShouldBe("Magnum primer");
            variant.Parent.ShouldBe(new RecipeParent(recipe.Id, 1));
        });

        [AvaloniaFact]
        public Task Rename_and_add_note_change_the_recipe() => RunAsync(async () =>
        {
            await Database.CreateAsync("Varmint");
            await Database.CreateAsync("Match");
            await OpenAsync();
            await SelectAsync("Varmint");

            await OpenFormAsync("Rename");
            Enter("recipe name", "match");
            await ClickAsync("Save");
            Form().ErrorMessage.ShouldBe("A recipe for this cartridge is already named 'Match'.");
            Enter("recipe name", "Zero");
            await SaveAsync();
            Rows().ShouldBe(["[6x45mm]", "Match", "Zero"]);

            await OpenFormAsync("Add note");
            await ClickAsync("Save");
            Form().ErrorMessage.ShouldBe("The text of the note is required.");
            Enter("Note", "Shoots well");
            await SaveAsync();
            Texts().ShouldContain("Shoots well");
        });

        [AvaloniaFact]
        public Task Only_archiving_asks_for_confirmation() => RunAsync(async () =>
        {
            await Database.CreateAsync("Varmint");
            await OpenAsync();
            await SelectAsync("Varmint");

            await ClickAsync("Archive");
            await ClickAsync("Cancel");
            await WaitAsync(() => !Dialogs().Any());
            ViewModel.Details!.IsArchived.ShouldBeFalse();

            await ClickAsync("Archive");
            await ClickAsync("Archive");
            await WaitAsync(() => ViewModel.Details is null);
            Rows().ShouldBeEmpty();

            ViewModel.ShowArchived = true;
            await SelectAsync("Varmint");
            await ClickAsync("Restore");
            await WaitAsync(() => ViewModel.Details is { IsArchived: false });
            Dialogs().ShouldBeEmpty();
            Buttons().ShouldBe(["Revise", "Correct", "Create variant", "Rename", "Add note", "Archive"]);
        });

        [AvaloniaFact]
        public Task An_older_revision_cannot_be_revised_or_corrected() => RunAsync(async () =>
        {
            Recipe recipe = await Database.CreateAsync("Varmint");
            await ChangeAsync(writer => writer.ReviseAsync(
                recipe.Id, recipe.Version,
                RecipeTestDatabase.Values with { Details = new RecipeDetails(new(25m, WeightUnit.Grain)) }, null,
                CancellationToken));
            await OpenAsync();
            await SelectAsync("Varmint");

            Find<ComboBox>("RevisionBox").SelectedIndex = 1;

            Buttons().ShouldBe(["Create variant", "Rename", "Add note", "Archive"]);
        });

        [AvaloniaFact]
        public Task A_recipe_that_changed_elsewhere_has_to_be_reloaded() => RunAsync(async () =>
        {
            Recipe recipe = await Database.CreateAsync("Varmint");
            await OpenAsync();
            await SelectAsync("Varmint");
            await OpenFormAsync("Revise");
            Enter("charge weight", "24.6");
            await ChangeAsync(writer => writer.ReviseAsync(
                recipe.Id, recipe.Version,
                RecipeTestDatabase.Values with { Details = new RecipeDetails(new(25m, WeightUnit.Grain)) }, null,
                CancellationToken));

            await ClickAsync("Save");
            Form().ErrorMessage!.ShouldStartWith("The recipe was changed after you opened this form, so nothing was saved.");
            Input<TextBox>("charge weight").Text.ShouldBe("24.6");
            Button("Save").IsEffectivelyEnabled.ShouldBeFalse();

            await ClickAsync("Reload recipe");
            await WaitAsync(() => !Form().IsStale);
            Input<TextBox>("charge weight").Text.ShouldBe("25");
            Form().ErrorMessage.ShouldBeNull();
            Form().HasChanges.ShouldBeFalse();
            Form().Explanation!.ShouldStartWith("This adds revision 3.");

            Enter("charge weight", "25.2");
            await SaveAsync();
            ViewModel.Details!.Recipe.CurrentRevision.Number.ShouldBe(3);
        });

        [AvaloniaFact]
        public Task Cancel_asks_only_if_something_changed() => RunAsync(async () =>
        {
            await Database.CreateAsync("Varmint");
            await OpenAsync();
            await SelectAsync("Varmint");

            await OpenFormAsync("Correct");
            Enter("headstamp", "LC");
            Enter("headstamp", "");
            await ClickAsync("Cancel");
            await WaitAsync(() => !Dialogs().Any());

            await OpenFormAsync("Correct");
            Choose("COAL unit", "mm");
            await ClickAsync("Cancel");
            await ClickAsync("Keep editing");
            await WaitAsync(() => Dialogs().Length == 1);
            Input<ComboBox>("COAL unit").SelectedItem.ShouldBe("mm");
            Input<TextBox>("COAL").Text.ShouldBe("2.260");

            await ClickAsync("Cancel");
            await ClickAsync("Discard");
            await WaitAsync(() => !Dialogs().Any());
            (await FindAsync("Varmint")).Version.ShouldBe(1);
        });

        [AvaloniaFact]
        public Task Models_and_types_are_suggested_for_the_make() => RunAsync(async () =>
        {
            await Database.CreateAsync("Varmint");
            RecipeValues berger = RecipeTestDatabase.Values with
            {
                Components = RecipeTestDatabase.Values.Components with
                {
                    Projectile = new ProjectileProduct("Berger", "FB", new(52m, WeightUnit.Grain)),
                    Powder = new PowderProduct("imr", "4198")
                }
            };
            (await Database.WriteAsync(writer => writer.CreateAsync("Other", RecipeTestDatabase.SixByFortyFive.Id, berger,
                                                                    null, CancellationToken))).IsSuccess.ShouldBeTrue();
            await OpenAsync();
            await OpenFormAsync("New recipe");

            Suggestions("projectile make").ShouldBe(["Berger", "Hornady"]);
            Suggestions("projectile model").ShouldBe(["FB", "V-MAX"]);
            Suggestions("powder make").Count().ShouldBe(1);

            Enter("projectile model", "Custom");
            Enter("projectile make", "hornady");
            Suggestions("projectile model").ShouldBe(["V-MAX"]);
            Input<AutoCompleteBox>("projectile model").Text.ShouldBe("Custom");
            Enter("powder make", "IMR");
            Suggestions("powder type").ShouldBe(["4198", "8208 XBR"]);
        });

        void EnterProducts()
        {
            Enter("projectile make", "Berger");
            Enter("projectile model", "FB");
            Enter("projectile weight", "52");
            Enter("powder make", "Hodgdon");
            Enter("powder type", "H335");
            Enter("primer make", "CCI");
            Enter("primer type", "400");
        }

        async Task OpenFormAsync(string button)
        {
            await ClickAsync(button);
            await WaitAsync(() => Dialogs().Length == 1);
        }

        /// <summary>
        ///     Saves the form, and waits until the screen shows the result.
        /// </summary>
        async Task SaveAsync()
        {
            RecipeFormViewModel form = Form();
            await ClickAsync("Save");
            form.ErrorMessage.ShouldBeNull();
            await WaitAsync(() => !Dialogs().Any() && ViewModel.Details?.Recipe.Id == form.SavedRecipeId &&
                                  ViewModel.DetailsTask.IsCompleted && Commands().All(command => !command.IsRunning));
        }

        IEnumerable<IAsyncRelayCommand> Commands() =>
        [
            ViewModel.CreateRecipeCommand, ViewModel.ReviseCommand, ViewModel.CorrectCommand,
            ViewModel.CreateVariantCommand, ViewModel.RenameCommand, ViewModel.AddNoteCommand
        ];

        /// <summary>
        ///     Clicks a button in the topmost dialog, or on the screen if there is no dialog.
        /// </summary>
        async Task ClickAsync(string name)
        {
            Button button = Button(name);
            button.IsEffectivelyEnabled.ShouldBeTrue($"{name} is disabled");
            button.Command!.Execute(button.CommandParameter);
            if (name is "Save" or "Reload recipe")
            {
                IAsyncRelayCommand command = (IAsyncRelayCommand)button.Command;
                await WaitAsync(() => !command.IsRunning);
            }

            Dispatcher.UIThread.RunJobs();
        }

        Button Button(string name)
        {
            Dispatcher.UIThread.RunJobs();
            return Top().GetVisualDescendants().OfType<Button>()
                        .Single(button => button.IsEffectivelyVisible &&
                                          (button.Content as string == name || AutomationProperties.GetName(button) == name));
        }

        /// <summary>
        ///     The buttons for the selected recipe that can be used.
        /// </summary>
        IEnumerable<string> Buttons() =>
            Find<WrapPanel>("RecipeButtons").Children.OfType<Button>()
                                            .Where(button => button is { IsVisible: true, IsEffectivelyEnabled: true })
                                            .Select(button => (string)button.Content!);

        RecipeFormViewModel Form() => (RecipeFormViewModel)Dialogs()[0].Content!;

        OverlayDialog[] Dialogs()
        {
            Dispatcher.UIThread.RunJobs();
            return Window.GetVisualDescendants().OfType<OverlayDialog>().ToArray();
        }

        Avalonia.Visual Top() => Dialogs().LastOrDefault() ?? (Avalonia.Visual)Window;

        T Input<T>(string name) where T : Control
        {
            Dispatcher.UIThread.RunJobs();
            return Top().GetVisualDescendants().OfType<T>()
                        .Single(control => AutomationProperties.GetName(control) == name);
        }

        void Enter(string name, string text)
        {
            switch (Input<Control>(name))
            {
                case AutoCompleteBox box:
                    box.Text = text;
                    break;
                case TextBox box:
                    box.Text = text;
                    break;
            }

            Dispatcher.UIThread.RunJobs();
        }

        void Choose(string name, string item) => Input<ComboBox>(name).SelectedItem = item;

        IEnumerable<string> Suggestions(string name) => Input<AutoCompleteBox>(name).ItemsSource!.Cast<string>();

        static async Task WaitAsync(Func<bool> condition)
        {
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                Dispatcher.UIThread.RunJobs();
                if (condition())
                {
                    return;
                }

                await Task.Delay(10, CancellationToken);
            }

            throw new TimeoutException("The screen did not reach the expected state.");
        }
    }
}
