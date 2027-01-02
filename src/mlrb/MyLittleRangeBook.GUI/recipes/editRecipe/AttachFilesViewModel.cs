using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     Attaches files that were already chosen, all of them or none.
    /// </summary>
    public sealed class AttachFilesViewModel : RecipeFormViewModel
    {
        static readonly RecipeChoice[] Kinds = new[]
        {
            RecipeAttachmentKind.GroupImage, RecipeAttachmentKind.QuickLoad, RecipeAttachmentKind.GordonsReloadingTool,
            RecipeAttachmentKind.ShotView, RecipeAttachmentKind.Other
        }.Select(kind => new RecipeChoice(RecipeText.Describe(kind), kind)).ToArray();

        readonly FileInput[]       _files;
        readonly int               _revisionNumber;
        readonly RecipeChoiceInput _target = new("Attach to", "attach to");

        /// <param name="revisionNumber">The revision to offer besides the whole recipe.</param>
        /// <param name="files">The files, with their suggested kinds.</param>
        public AttachFilesViewModel(RecipeWithCartridge                      item,
                                    int                                      revisionNumber,
                                    IEnumerable<NewRecipeAttachment>         files,
                                    IServiceScopeFactory                     scopes,
                                    Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(item, scopes, dialogServiceFactory)
        {
            _revisionNumber = revisionNumber;
            _files          = files.Select(file => new FileInput(file)).ToArray();
            Groups =
            [
                new RecipeInputGroup("Recipe", [_target]),
                .. _files.Select(file => new RecipeInputGroup(file.File.FileName, [file.Kind, file.Note]))
            ];
            Start();
        }

        public override string Title => _files.Length == 1 ? "Attach file" : $"Attach {_files.Length} files";

        public override string Explanation => "The recipe keeps its own copy of each file.";

        protected override void Fill()
        {
            RecipeChoice revision = new($"Revision {_revisionNumber}", _revisionNumber);
            _target.Fill([revision, new RecipeChoice("Whole recipe", null)], revision);
            foreach (FileInput file in _files)
            {
                file.Kind.Fill(Kinds, Kinds.Single(kind => Equals(kind.Value, file.File.Kind)));
                file.Note.Text = null;
            }
        }

        protected override async Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer)
        {
            NewRecipeAttachment[] attachments = _files.Select(file => file.File with
            {
                Kind = (RecipeAttachmentKind)file.Kind.Selected!.Value!,
                Note = file.Note.Text
            }).ToArray();
            return RequireChange(await writer.AddAttachmentsAsync(Recipe.Id, Recipe.Version, attachments,
                                                                  (int?)_target.Selected!.Value));
        }

        sealed class FileInput(NewRecipeAttachment file)
        {
            public NewRecipeAttachment File => file;
            public RecipeChoiceInput Kind { get; } = new("Kind", $"kind of {file.FileName}");
            public RecipeTextInput Note { get; } = new("Note", $"note of {file.FileName}", false);
        }
    }
}
