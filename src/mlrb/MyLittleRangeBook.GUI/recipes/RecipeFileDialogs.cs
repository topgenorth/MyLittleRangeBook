using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    /// <param name="Length">The size in bytes, or null if it isn't known.</param>
    public sealed record PickedFile(string Name, long? Length, Func<Task<Stream>> OpenAsync);

    /// <summary>
    ///     The system's dialogs for the files of a recipe.
    /// </summary>
    public interface IRecipeFileDialogs
    {
        /// <summary>
        ///     Asks for the files to attach. Empty if the user cancels.
        /// </summary>
        Task<IReadOnlyList<PickedFile>> PickAsync();

        /// <summary>
        ///     Asks where to save a file, and writes it there unless the user cancels.
        /// </summary>
        Task SaveAsync(string fileName, byte[] bytes);
    }

    public sealed class RecipeFileDialogs(IDialogParticipant participant) : IRecipeFileDialogs
    {
        public async Task<IReadOnlyList<PickedFile>> PickAsync()
        {
            List<PickedFile> picked = [];
            foreach (IStorageFile file in await participant.OpenFileDialogAsync("Attach files", null, true) ?? [])
            {
                StorageItemProperties properties = await file.GetBasicPropertiesAsync();
                picked.Add(new PickedFile(file.Name, (long?)properties.Size, file.OpenReadAsync));
            }

            return picked;
        }

        public async Task SaveAsync(string fileName, byte[] bytes)
        {
            SaveFilePickerResult? picked = await participant.SafeFileDialogAsync("Save attachment",
                                                                                 suggestedFileName: fileName);
            if (picked?.File is { } file)
            {
                await using Stream stream = await file.OpenWriteAsync();
                await stream.WriteAsync(bytes);
            }
        }
    }
}
