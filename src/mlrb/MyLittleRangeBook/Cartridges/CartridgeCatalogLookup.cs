using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Cartridges
{
    /// <summary>
    ///     Finds a cartridge from what a user typed.
    /// </summary>
    public static class CartridgeCatalogLookup
    {
        /// <summary>
        ///     Finds one cartridge, retired or not. The failure message suggests similar names, or lists the IDs if the
        ///     name is ambiguous.
        /// </summary>
        /// <param name="catalogService">The catalog to search.</param>
        /// <param name="cartridge">
        ///     The ID, name, or alias, ignoring case and surrounding whitespace. An ID wins over another cartridge's name.
        /// </param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        public static async Task<Result<CartridgeCatalogItem>> FindCartridgeAsync(
            this ICartridgeCatalogService catalogService,
            string?                       cartridge,
            CancellationToken             cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(cartridge))
            {
                return Result.Fail<CartridgeCatalogItem>("A cartridge is required.");
            }

            string text = cartridge.Trim();
            Result<IReadOnlyList<CartridgeCatalogItem>> catalog =
                await catalogService.GetAllAsync(true, cancellationToken).ConfigureAwait(false);
            if (catalog.IsFailed)
            {
                return catalog.ToResult();
            }

            if (MlrbId.TryParse(text, null, out MlrbId cartridgeId) &&
                catalog.Value.FirstOrDefault(item => item.Id == cartridgeId) is { } itemWithId)
            {
                return itemWithId;
            }

            string name = CartridgeCatalogService.NormalizeName(text);
            CartridgeCatalogItem[] matches = catalog.Value
                                                    .Where(item => item.SearchNames().Any(
                                                               searchName => CartridgeCatalogService
                                                                                .NormalizeName(searchName) == name))
                                                    .ToArray();

            return matches.Length switch
            {
                0 => Result.Fail<CartridgeCatalogItem>($"Cartridge '{text}' was not found." +
                                                       Suggest(name, catalog.Value)),
                1 => matches[0],
                _ => Result.Fail<CartridgeCatalogItem>(
                    $"'{text}' matches more than one cartridge. Use an ID instead: " +
                    string.Join("; ", matches.Select(item => $"{item.Name} [{item.Id}]")) + ".")
            };
        }

        /// <summary>
        ///     Names a few cartridges that contain the text, because it's easy to leave out the leading dot of ".223".
        /// </summary>
        static string Suggest(string normalizedName, IEnumerable<CartridgeCatalogItem> catalog)
        {
            string[] names = catalog.Where(item => item.SearchNames().Any(
                                               searchName => CartridgeCatalogService.NormalizeName(searchName)
                                                                                    .Contains(normalizedName)))
                                    .Select(item => $"'{item.Name}'")
                                    .Take(5)
                                    .ToArray();
            return names.Length == 0 ? string.Empty : $" Similar cartridges: {string.Join(", ", names)}.";
        }
    }
}
