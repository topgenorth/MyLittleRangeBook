using System.Security.Cryptography;
using System.Text;
using FluentResults;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class RecipeAttachmentTests : IAsyncLifetime
    {
        static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

        readonly RecipeTestDatabase _database = new();

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public async ValueTask InitializeAsync() => await _database.CreateMediaAssetsTableAsync();

        public ValueTask DisposeAsync() => _database.DisposeAsync();

        [Fact]
        public async Task An_attachment_is_recorded_in_the_stream_and_its_file_is_stored_unchanged()
        {
            Recipe recipe = await _database.CreateAsync();
            NewRecipeAttachment image = new(@"C:\photos\group.png", RecipeAttachmentKind.GroupImage, s_png)
            {
                Note = " 100 yd "
            };

            (await AddAsync(recipe.Id, image, 1)).Value.ShouldBe(new RecipeChange(true, 1));

            Recipe           changed    = await _database.LoadAsync(recipe.Id);
            RecipeAttachment attachment = changed.Attachments.ShouldHaveSingleItem();
            changed.Version.ShouldBe(recipe.Version + 1);
            attachment.ShouldBe(new RecipeAttachment(
                1, 1, RecipeAttachmentKind.GroupImage, "group.png", "image/png", s_png.Length,
                Convert.ToHexString(SHA256.HashData(s_png)), attachment.MediaAssetId, "100 yd", attachment.AddedUtc));
            (await FindFileAsync(changed, 1)).Value.Bytes.ShouldBe(s_png);
        }

        [Fact]
        public async Task Removing_keeps_the_stored_file_and_never_reuses_the_number()
        {
            MlrbId id = (await _database.CreateAsync()).Id;
            await AddAsync(id, File("a.lod", 1), 1);
            await AddAsync(id, File("b.lod", 2), 1);

            (await RemoveAsync(id, 2)).IsSuccess.ShouldBeTrue();

            Recipe recipe = await _database.LoadAsync(id);
            recipe.Attachments.ShouldHaveSingleItem().Number.ShouldBe(1);
            (await FindFileAsync(recipe, 2)).Errors.ShouldHaveSingleItem().Message
                                            .ShouldBe("Recipe '75gr V-MAX' has no attachment 2.");
            (await RemoveAsync(id, 2)).Errors.ShouldHaveSingleItem().Message
                                      .ShouldBe("Recipe '75gr V-MAX' has no attachment 2.");
            (await CountStoredFilesAsync()).ShouldBe(2);

            // The same file can be attached again once it is removed.
            (await AddAsync(id, File("b.lod", 2), 1)).IsSuccess.ShouldBeTrue();
            (await _database.LoadAsync(id)).Attachments[^1].Number.ShouldBe(3);
        }

        [Fact]
        public async Task The_same_contents_are_refused_only_for_the_same_revision()
        {
            MlrbId id = (await CreateRevisedAsync()).Id;
            await AddAsync(id, File("a.lod", 1), 1);

            (await AddAsync(id, File("copy.lod", 1), 1)).Errors.ShouldHaveSingleItem().Message
               .ShouldBe("The same file is already attached to revision 1, as attachment 1 (a.lod).");
            (await AddAsync(id, File("a.lod", 1), 2)).IsSuccess.ShouldBeTrue();
            (await AddAsync(id, File("a.lod", 1), null)).IsSuccess.ShouldBeTrue();
            (await AddAsync(id, File("a.lod", 1), null)).Errors.ShouldHaveSingleItem().Message
               .ShouldBe("The same file is already attached to the whole recipe, as attachment 3 (a.lod).");

            Recipe recipe = await _database.LoadAsync(id);
            recipe.FindAttachments(1).Select(attachment => attachment.Number).ShouldBe([3, 1]);
            recipe.FindAttachments(2).Select(attachment => attachment.Number).ShouldBe([3, 2]);
            recipe.FindAttachments().Select(attachment => attachment.Number).ShouldBe([3, 1, 2]);
            (await CountStoredFilesAsync()).ShouldBe(3);
        }

        [Fact]
        public async Task Several_files_are_attached_together_or_not_at_all()
        {
            Recipe recipe = await _database.CreateAsync();
            await AddAsync(recipe.Id, File("a.lod", 1), 1);

            (await AddAsync(recipe.Id, [File("ok.lod", 2), File("a2.lod", 1), File("empty.lod"), File("ok2.lod", 2)], 1))
               .Errors.Select(error => error.Message).ShouldBe(
                [
                    "a2.lod: The same file is already attached to revision 1, as attachment 1 (a.lod).",
                    "empty.lod: The file is empty.", "ok2.lod: This is the same file as ok.lod."
                ]);
            (await CountStoredFilesAsync()).ShouldBe(1);

            (await AddAsync(recipe.Id, [File("b.lod", 2), File("c.lod", 3)], 1)).IsSuccess.ShouldBeTrue();
            recipe = await _database.LoadAsync(recipe.Id);
            recipe.Attachments.Select(attachment => (attachment.Number, attachment.FileName))
                  .ShouldBe([(1, "a.lod"), (2, "b.lod"), (3, "c.lod")]);
            (await FindFileAsync(recipe, 3)).Value.Bytes.ShouldBe([3]);
        }

        [Fact]
        public async Task A_refused_attachment_stores_nothing()
        {
            Recipe recipe = await _database.CreateAsync();
            NewRecipeAttachment file = File("a.lod", 1);

            (await AddAsync(recipe.Id, file, 7)).Errors.ShouldHaveSingleItem().Message.ShouldContain("has no revision 7");
            (await AddAsync(recipe.Id, file with { Kind = RecipeAttachmentKind.GroupImage }, 1))
               .Errors.ShouldHaveSingleItem().Message.ShouldBe("A group image must be a PNG, JPEG, BMP, or GIF file.");
            (await _database.WriteAsync(writer => writer.AddAttachmentsAsync(
                recipe.Id, recipe.Version - 1, [file], 1, CancellationToken))).Errors.ShouldHaveSingleItem()
                                                                            .ShouldBeOfType<StaleRecipeError>();

            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);
            (await CountStoredFilesAsync()).ShouldBe(0);
        }

        [Fact]
        public async Task A_velocity_can_only_refer_to_an_attachment_of_the_recipe()
        {
            Recipe recipe = await _database.CreateAsync();
            PredictedVelocity predicted = new(new(2750m, VelocityUnit.FeetPerSecond), "GRT", new(24m, LengthUnit.Inch))
            {
                AttachmentNumber = 1
            };
            ActualVelocity actual = new(new(2700m, VelocityUnit.FeetPerSecond), await _database.CreateFirearmAsync())
            {
                AttachmentNumber = 1
            };

            (await _database.WriteAsync(writer => writer.AddPredictedVelocityAsync(
                recipe.Id, recipe.Version, predicted, cancellationToken: CancellationToken)))
               .Errors.ShouldHaveSingleItem().Message.ShouldBe("Recipe '75gr V-MAX' has no attachment 1.");
            (await _database.WriteAsync(writer => writer.AddActualVelocityAsync(
                recipe.Id, recipe.Version, actual, cancellationToken: CancellationToken)))
               .Errors.ShouldHaveSingleItem().Message.ShouldBe("Recipe '75gr V-MAX' has no attachment 1.");
            (await _database.LoadAsync(recipe.Id)).Version.ShouldBe(recipe.Version);
        }

        [Fact]
        public async Task Nothing_is_recorded_when_the_file_cannot_be_stored()
        {
            Recipe recipe = await _database.CreateAsync();
            await ExecuteAsync("DROP TABLE media_assets;");

            (await AddAsync(recipe.Id, File("a.lod", 1), 1)).IsFailed.ShouldBeTrue();

            Recipe unchanged = await _database.LoadAsync(recipe.Id);
            unchanged.Version.ShouldBe(recipe.Version);
            unchanged.Attachments.ShouldBeEmpty();
        }

        [Fact]
        public async Task Attachments_of_an_archived_recipe_can_be_read_but_not_changed()
        {
            MlrbId id = (await _database.CreateAsync()).Id;
            await AddAsync(id, File("a.lod", 1), 1);
            int version = (await _database.LoadAsync(id)).Version;
            await _database.WriteAsync(writer => writer.ArchiveAsync(id, version, CancellationToken));

            (await AddAsync(id, File("b.lod", 2), 1)).Errors.ShouldHaveSingleItem().Message.ShouldContain("is archived");
            (await RemoveAsync(id, 1)).Errors.ShouldHaveSingleItem().Message.ShouldContain("is archived");
            (await FindFileAsync(await _database.LoadAsync(id), 1)).Value.Bytes.ShouldBe([1]);
            (await CountStoredFilesAsync()).ShouldBe(1);
        }

        [Fact]
        public async Task A_variant_starts_without_attachments()
        {
            MlrbId id = (await _database.CreateAsync()).Id;
            await AddAsync(id, File("a.lod", 1), 1);
            int version = (await _database.LoadAsync(id)).Version;
            RecipeValues values = RecipeTestDatabase.Values with
            {
                Components = RecipeTestDatabase.Values.Components with { Powder = new PowderProduct("IMR", "4895") }
            };

            Result<MlrbId> variant = await _database.WriteAsync(writer => writer.CreateVariantAsync(
                id, version, 1, "Variant", values, cancellationToken: CancellationToken));

            (await _database.LoadAsync(variant.Value)).Attachments.ShouldBeEmpty();
        }

        [Fact]
        public async Task A_stored_file_that_is_damaged_or_missing_is_reported()
        {
            MlrbId id = (await _database.CreateAsync()).Id;
            await AddAsync(id, File("a.lod", 1), 1);
            Recipe recipe = await _database.LoadAsync(id);

            await ExecuteAsync("UPDATE media_assets SET image_data = x'02';");
            (await FindFileAsync(recipe, 1)).Errors.ShouldHaveSingleItem().Message
               .ShouldBe("The stored file of attachment 1 (a.lod) is damaged: its contents have changed since it was added.");

            await ExecuteAsync("DELETE FROM media_assets;");
            (await FindFileAsync(recipe, 1)).IsFailed.ShouldBeTrue();
        }

        [Fact]
        public async Task A_recipe_saved_before_attachments_existed_can_get_one()
        {
            MlrbId id = (await _database.CreateAsync()).Id;
            await ExecuteAsync(
                "UPDATE fi_doc_recipe SET data = json_remove(data, '$.attachments', '$.lastAttachmentNumber');");

            (await AddAsync(id, File("a.lod", 1), 1)).IsSuccess.ShouldBeTrue();

            (await _database.LoadAsync(id)).Attachments.ShouldHaveSingleItem().Number.ShouldBe(1);
        }

        [Fact]
        public void The_size_and_name_of_a_file_are_checked()
        {
            Messages(new NewRecipeAttachment(" ", RecipeAttachmentKind.Other, [])).ShouldBe(
                ["A file name is required.", "The file is empty."]);
            Messages(new NewRecipeAttachment("a.pdf", RecipeAttachmentKind.Other,
                                             new byte[RecipeValidator.MaxAttachmentBytes])).ShouldBeEmpty();
            Messages(new NewRecipeAttachment("a.pdf", RecipeAttachmentKind.Other,
                                             new byte[RecipeValidator.MaxAttachmentBytes + 1]))
               .ShouldBe(["The file is larger than 25 MB."]);

            static IEnumerable<string> Messages(NewRecipeAttachment attachment) =>
                RecipeValidator.Validate(attachment).Errors.Select(error => error.Message);
        }

        [Theory]
        [InlineData("IMG_0001.HEIC", "anything", RecipeAttachmentKind.Other)]
        [InlineData("renamed.jpg", "\0\0\0\u0018ftypheic", RecipeAttachmentKind.GroupImage)]
        [InlineData("renamed.pdf", "\0\0\0\u0018ftypmif1", RecipeAttachmentKind.Other)]
        public void A_heic_photo_is_refused_whatever_its_name_or_kind(string name, string start, RecipeAttachmentKind kind) =>
            RecipeValidator.Validate(new NewRecipeAttachment(name, kind, Encoding.ASCII.GetBytes(start)))
                           .Errors.ShouldHaveSingleItem().Message
                           .ShouldBe("HEIC photos can't be attached yet. Convert the photo to JPEG first.");

        [Theory]
        [InlineData("Group.JPG", RecipeAttachmentKind.GroupImage)]
        [InlineData("load.lod", RecipeAttachmentKind.QuickLoad)]
        [InlineData("load.grtload", RecipeAttachmentKind.GordonsReloadingTool)]
        [InlineData("shots.csv", RecipeAttachmentKind.ShotView)]
        [InlineData("manual.pdf", RecipeAttachmentKind.Other)]
        [InlineData("no-extension", RecipeAttachmentKind.Other)]
        public void The_kind_is_suggested_from_the_extension(string fileName, RecipeAttachmentKind kind) =>
            RecipeAttachmentKinds.Suggest(fileName).ShouldBe(kind);

        static NewRecipeAttachment File(string name, params byte[] bytes) =>
            new(name, RecipeAttachmentKind.QuickLoad, bytes);

        async Task<Recipe> CreateRevisedAsync()
        {
            Recipe recipe = await _database.CreateAsync();
            await _database.WriteAsync(writer => writer.ReviseAsync(
                recipe.Id, recipe.Version,
                RecipeTestDatabase.Values with { Details = new RecipeDetails(new(24.6m, WeightUnit.Grain)) },
                cancellationToken: CancellationToken));
            return await _database.LoadAsync(recipe.Id);
        }

        Task<Result<RecipeChange>> AddAsync(MlrbId id, NewRecipeAttachment attachment, int? revision) =>
            AddAsync(id, [attachment], revision);

        async Task<Result<RecipeChange>> AddAsync(MlrbId id, NewRecipeAttachment[] attachments, int? revision)
        {
            int version = (await _database.LoadAsync(id)).Version;
            return await _database.WriteAsync(writer => writer.AddAttachmentsAsync(
                id, version, attachments, revision, CancellationToken));
        }

        async Task<Result<RecipeChange>> RemoveAsync(MlrbId id, int number)
        {
            int version = (await _database.LoadAsync(id)).Version;
            return await _database.WriteAsync(writer => writer.RemoveAttachmentAsync(id, version, number, CancellationToken));
        }

        Task<Result<RecipeAttachmentFile>> FindFileAsync(Recipe recipe, int number) =>
            _database.ReadAsync(reader => reader.FindAttachmentFileAsync(recipe, number, CancellationToken));

        async Task<long> CountStoredFilesAsync()
        {
            await using SqliteConnection connection = new(_database.ConnectionString);
            await connection.OpenAsync(CancellationToken);
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM media_assets;";
            return (long)(await command.ExecuteScalarAsync(CancellationToken))!;
        }

        Task ExecuteAsync(string sql) => _database.ExecuteAsync(sql);
    }
}
