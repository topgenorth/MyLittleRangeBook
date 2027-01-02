using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.Tests.Recipes;
using NSubstitute;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    /// <summary>
    ///     Attaches files, and shows, saves and removes them, through the recipe screen.
    /// </summary>
    public sealed class RecipeAttachmentFormTests : RecipeScreenTestBase
    {
        static readonly byte[] s_image = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        [AvaloniaFact]
        public Task Several_files_are_attached_to_the_viewed_revision_in_one_form() => RunAsync(async () =>
        {
            await OpenRevisedRecipeAsync();
            Texts().ShouldContain("This revision has no attachments.");
            Find<ComboBox>("RevisionBox").SelectedIndex = 1;
            Pick(File("group.png", s_image), File("load.lod", 1), File("photo.heic", 2), File("empty.csv"));

            await ClickAsync("Attach files");
            await WaitAsync(() => Dialogs().Length == 1);
            Texts().ShouldContain(text => text.Contains("photo.heic: HEIC photos can't be attached yet.") &&
                                          text.Contains("empty.csv: The file is empty."));
            await ClickAsync("OK");
            await WaitAsync(() => Dialogs() is [{ Content: AttachFilesViewModel }]);

            Form().Title.ShouldBe("Attach 2 files");
            Selected("attach to").ShouldBe("Revision 1");
            Selected("kind of group.png").ShouldBe("Group image");
            Selected("kind of load.lod").ShouldBe("QuickLOAD file");
            Enter("note of group.png", "100 yd");
            await SaveAsync();

            ViewModel.Details!.Recipe.Attachments
                     .Select(file => (file.Number, file.RevisionNumber, file.Kind, file.FileName, file.Note))
                     .ShouldBe([
                          (1, 1, RecipeAttachmentKind.GroupImage, "group.png", "100 yd"),
                          (2, 1, RecipeAttachmentKind.QuickLoad, "load.lod", null)
                      ]);
            ViewModel.Details.SelectedRevision!.Number.ShouldBe(1);
            Texts().ShouldContain("group.png");
            Find<ComboBox>("RevisionBox").SelectedIndex = 0;
            Texts().ShouldNotContain("group.png");
        });

        [AvaloniaFact]
        public Task A_file_of_the_whole_recipe_shows_on_every_revision() => RunAsync(async () =>
        {
            await OpenRevisedRecipeAsync();
            Pick(File("manual.pdf", 1));

            await OpenFormAsync("Attach files");
            Select("attach to", "Whole recipe");
            await SaveAsync();

            Texts().ShouldContain("Whole recipe");
            Texts().ShouldContain("manual.pdf");
            Find<ComboBox>("RevisionBox").SelectedIndex = 1;
            Texts().ShouldContain("manual.pdf");
        });

        [AvaloniaFact]
        public Task A_refused_file_keeps_the_form_open_and_attaches_nothing() => RunAsync(async () =>
        {
            await OpenRevisedRecipeAsync();
            Pick(File("good.lod", 1), File("fake.png", 2));
            await OpenFormAsync("Attach files");

            await ClickAsync("Save");
            Form().ErrorMessage.ShouldBe("fake.png: A group image must be a PNG, JPEG, BMP, or GIF file.");
            (await FindAsync("Varmint")).Attachments.ShouldBeEmpty();

            Select("kind of fake.png", "Other");
            await SaveAsync();
            ViewModel.Details!.Recipe.Attachments.Count.ShouldBe(2);
        });

        [AvaloniaFact]
        public Task Canceling_or_failing_to_pick_files_opens_no_form() => RunAsync(async () =>
        {
            await OpenRevisedRecipeAsync();
            Pick();
            await ClickAsync("Attach files");
            await WaitAsync(() => !ViewModel.AttachFilesCommand.IsRunning);
            Dialogs().ShouldBeEmpty();

            bool opened = false;
            Files.PickAsync().Returns([
                new PickedFile("huge.png", RecipeValidator.MaxAttachmentBytes + 1L, () =>
                {
                    opened = true;
                    return Task.FromResult<Stream>(new MemoryStream());
                }),
                new PickedFile("locked.lod", 1, () => throw new IOException("It is locked."))
            ]);
            await ClickAsync("Attach files");
            await WaitAsync(() => Dialogs().Length == 1);
            Texts().ShouldContain(text => text.Contains("huge.png: The file is larger than 25 MB.") &&
                                          text.Contains("locked.lod: It is locked."));
            opened.ShouldBeFalse();
            await ClickAsync("OK");
            await WaitAsync(() => !ViewModel.AttachFilesCommand.IsRunning);
            Dialogs().ShouldBeEmpty();
        });

        [AvaloniaFact]
        public Task An_image_has_a_thumbnail_and_opens_full_size() => RunAsync(async () =>
        {
            await OpenRevisedRecipeAsync(new NewRecipeAttachment("group.png", RecipeAttachmentKind.GroupImage, s_image),
                                         new NewRecipeAttachment("damaged.png", RecipeAttachmentKind.GroupImage, [.. s_image, 0]),
                                         new NewRecipeAttachment("load.lod", RecipeAttachmentKind.QuickLoad, [1]));
            // The drawing backend of the tests decodes anything, so damage the stored file instead of the image.
            await Database.ExecuteAsync($"UPDATE media_assets SET image_data = x'00' WHERE length(image_data) = {s_image.Length + 1};");
            await ViewModel.RefreshCommand.ExecuteAsync(null);
            IReadOnlyList<RecipeAttachmentViewModel> attachments = ViewModel.Details!.SelectedRevision!.Attachments;
            await WaitAsync(() => attachments.All(attachment => attachment.Thumbnail.IsCompleted));

            attachments[0].Thumbnail.Result.ShouldNotBeNull();
            attachments[1].Thumbnail.Result.ShouldBeNull();
            await WaitAsync(() => Texts().Contains("No preview"));
            Button("View attachment 1").GetVisualDescendants().OfType<Image>().Single().Source
                                       .ShouldBe(attachments[0].Thumbnail.Result);
            Should.Throw<InvalidOperationException>(() => Button("View attachment 3"));

            await ClickAsync("View attachment 1");
            await WaitAsync(() => Window.OwnedWindows.Count == 1);
            Window viewer = Window.OwnedWindows[0];
            viewer.Title.ShouldBe("group.png");
            ((Image)viewer.Content!).Source.ShouldBeOfType<Bitmap>().ShouldNotBe(attachments[0].Thumbnail.Result);
            viewer.Close();
            await WaitAsync(() => !ViewModel.ViewAttachmentCommand.IsRunning);

            await ClickAsync("View attachment 2");
            await WaitAsync(() => Dialogs().Length == 1);
            Texts().ShouldContain(text => text.StartsWith("The stored file of attachment 2 (damaged.png) is damaged"));
        });

        [AvaloniaFact]
        public Task An_attachment_is_saved_to_disk_and_removed_after_asking() => RunAsync(async () =>
        {
            await OpenRevisedRecipeAsync(new NewRecipeAttachment("load.lod", RecipeAttachmentKind.QuickLoad, [1, 2]));

            await ClickAsync("Save attachment 1");
            await WaitAsync(() => !ViewModel.SaveAttachmentCommand.IsRunning);
            await Files.Received(1).SaveAsync("load.lod", Arg.Is<byte[]>(bytes => bytes.SequenceEqual(new byte[] { 1, 2 })));

            Files.SaveAsync(Arg.Any<string>(), Arg.Any<byte[]>()).Returns(Task.FromException(new IOException("Disk full.")));
            await ClickAsync("Save attachment 1");
            await WaitAsync(() => Dialogs().Length == 1);
            Texts().ShouldContain("'load.lod' could not be saved. Disk full.");
            await ClickAsync("OK");
            await WaitAsync(() => !Dialogs().Any());

            await ClickAsync("Remove attachment 1");
            await ClickAsync("Cancel");
            await WaitAsync(() => !Dialogs().Any());
            ViewModel.Details!.Recipe.Attachments.Count.ShouldBe(1);
            await ClickAsync("Remove attachment 1");
            Texts().ShouldContain(text => text.StartsWith("Remove 'load.lod' from revision 2?"));
            await ClickAsync("Remove");
            await WaitAsync(() => ViewModel.Details?.Recipe.Attachments.Count == 0);
        });

        [AvaloniaFact]
        public Task Attachments_of_an_archived_recipe_can_only_be_viewed_and_saved() => RunAsync(async () =>
        {
            await OpenRevisedRecipeAsync(new NewRecipeAttachment("group.png", RecipeAttachmentKind.GroupImage, s_image));
            await ClickAsync("Archive");
            await ClickAsync("Archive");
            await WaitAsync(() => ViewModel.Details is null);
            ViewModel.ShowArchived = true;
            await SelectAsync("Varmint");

            Button("View attachment 1").IsEffectivelyEnabled.ShouldBeTrue();
            Button("Save attachment 1").IsEffectivelyEnabled.ShouldBeTrue();
            Texts().ShouldNotContain("Attach files");
            Texts().ShouldNotContain("Remove");
        });

        /// <param name="attachments">Files to attach to revision 2, the current one.</param>
        async Task OpenRevisedRecipeAsync(params NewRecipeAttachment[] attachments)
        {
            await Database.CreateMediaAssetsTableAsync();
            Recipe recipe = await Database.CreateAsync("Varmint");
            await ChangeAsync(writer => writer.ReviseAsync(
                recipe.Id, recipe.Version,
                RecipeTestDatabase.Values with { Details = new RecipeDetails(new(25m, WeightUnit.Grain)) }, null,
                CancellationToken));
            if (attachments.Length > 0)
            {
                await ChangeAsync(writer => writer.AddAttachmentsAsync(recipe.Id, recipe.Version + 1, attachments, 2,
                                                                       CancellationToken));
            }

            await OpenAsync();
            await SelectAsync("Varmint");
        }

        static PickedFile File(string name, params byte[] bytes) =>
            new(name, bytes.Length, () => Task.FromResult<Stream>(new MemoryStream(bytes)));

        void Pick(params PickedFile[] files) => Files.PickAsync().Returns(files);

        string Selected(string name) => ((RecipeChoice)Input<ComboBox>(name).SelectedItem!).Text;

        void Select(string name, string text)
        {
            ComboBox box = Input<ComboBox>(name);
            box.SelectedItem = box.Items.Cast<RecipeChoice>().Single(choice => choice.Text == text);
            Dispatcher.UIThread.RunJobs();
        }
    }
}
