using System.Reflection;
using System.Text.Json;
using MyLittleRangeBook.Persistence;

namespace MyLittleRangeBook.Cartridges
{
    public interface ICartridgeReferenceCatalogProvider
    {
        Task<CartridgeReferenceCatalog> LoadAsync(CancellationToken cancellationToken = default);
    }

    public sealed class EmbeddedCartridgeReferenceCatalogProvider : ICartridgeReferenceCatalogProvider
    {
        public Task<CartridgeReferenceCatalog> LoadAsync(CancellationToken cancellationToken = default) =>
            CartridgeReferenceCatalogLoader.LoadAsync(cancellationToken);
    }

    public static class CartridgeReferenceCatalogLoader
    {
        const string EmbeddedResourceName = "MyLittleRangeBook.Cartridges.Reference.cartridge-catalog.v1.json";

        public static async Task<CartridgeReferenceCatalog> LoadAsync(CancellationToken cancellationToken = default)
        {
            Assembly assembly = typeof(CartridgeReferenceCatalogLoader).Assembly;
            await using Stream stream = assembly.GetManifestResourceStream(EmbeddedResourceName) ??
                                        throw new FileNotFoundException(
                                            $"Embedded resource '{EmbeddedResourceName}' not found.");

            CartridgeReferenceCatalog catalog =
                await JsonSerializer.DeserializeAsync(stream, MlrbJsonSerializerContext.Default.CartridgeReferenceCatalog,
                                                      cancellationToken).ConfigureAwait(false) ??
                throw new InvalidDataException("The embedded cartridge reference catalog is empty.");

            catalog.Validate();
            return catalog;
        }
    }
}