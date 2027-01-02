using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     Finds a cartridge as the user types any of its names.
    /// </summary>
    public sealed partial class RecipeCartridgePicker : ObservableObject
    {
        /// <param name="selectedId">The cartridge to start with, if it is one of the cartridges.</param>
        public RecipeCartridgePicker(IEnumerable<CartridgeCatalogItem> cartridges, MlrbId? selectedId)
        {
            Cartridges = cartridges.OrderBy(cartridge => cartridge.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            Selected   = Cartridges.FirstOrDefault(cartridge => cartridge.Id == selectedId);
            Text       = Selected?.Name;
        }

        public IReadOnlyList<CartridgeCatalogItem> Cartridges { get; }

        /// <summary>
        ///     Null if the text isn't the name of the cartridge that was picked.
        /// </summary>
        [ObservableProperty]
        public partial CartridgeCatalogItem? Selected { get; set; }

        [ObservableProperty]
        public partial string? Text { get; set; }

        /// <summary>
        ///     Decides which cartridges are listed for the text.
        /// </summary>
        public static bool Matches(string? search, object? item)
        {
            string name = CartridgeCatalogService.NormalizeName(search);
            return item is CartridgeCatalogItem cartridge &&
                   cartridge.SearchNames().Any(
                       searchName => CartridgeCatalogService.NormalizeName(searchName).Contains(name));
        }

        /// <summary>
        ///     The cartridge that was picked, or the only one that has exactly the text as a name.
        /// </summary>
        public CartridgeCatalogItem? Find()
        {
            if (Selected is not null)
            {
                return Selected;
            }

            string name = CartridgeCatalogService.NormalizeName(Text);
            CartridgeCatalogItem[] matches =
                Cartridges.Where(cartridge => cartridge.SearchNames().Any(
                                     searchName => CartridgeCatalogService.NormalizeName(searchName) == name))
                          .Take(2)
                          .ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }
    }
}
