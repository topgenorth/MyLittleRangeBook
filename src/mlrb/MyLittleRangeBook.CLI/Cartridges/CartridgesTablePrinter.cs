using MyLittleRangeBook.Console;
using Spectre.Console.Rendering;

namespace MyLittleRangeBook.Cartridges
{
    class CartridgesTablePrinter : IConsolePrinter
    {
        IEnumerable<CartridgeCatalogItem> _cartridges = [];

        public void Print(IAnsiConsole console)
        {
            console.Write(BuildRenderable());
        }

        public IRenderable BuildRenderable()
        {
            Table table = new Table()
                .Border(TableBorder.Rounded)
                .Expand()
                .BorderColor(Color.White)
                .AddColumn("Cartridge", col => col.Alignment(Justify.Left))
                .AddColumn("Common Name", col => col.Alignment(Justify.Left))
                .AddColumn("Aliases", col => col.Alignment(Justify.Left))
                .AddColumn("Source / class", col => col.Alignment(Justify.Left))
                .AddColumn("Use tags (descriptive)", col => col.Alignment(Justify.Left))
                .AddColumn("Projectile diameter", col => col.Alignment(Justify.Left))
                .AddColumn("Status", col => col.Alignment(Justify.Center))
                .AddColumn("Origin", col => col.Alignment(Justify.Center))
                .AddColumn("Id", col => col.Alignment(Justify.Center).Width(36));
            foreach (CartridgeCatalogItem cartridge in _cartridges)
            {
                table.AddRow(cartridge.Name,
                             cartridge.CommonName ?? string.Empty,
                             string.Join(", ", cartridge.Aliases.Select(alias => alias.Name)),
                             FormatSourceClasses(cartridge.Sources),
                             string.Join(", ", cartridge.UseTags),
                             FormatProjectileDiameters(cartridge),
                             FormatStatus(cartridge),
                             cartridge.IsBundled ? "Bundled" : "User",
                             cartridge.Id.ToString());
            }

            Panel p = new Panel(table).Expand().Border(BoxBorder.None);

            return p;
        }

        public CartridgesTablePrinter SetCartridges(IEnumerable<CartridgeCatalogItem> cartridges)
        {
            _cartridges = cartridges;

            return this;
        }

        static string FormatSourceClasses(IEnumerable<CartridgeSourceDesignation> sources) =>
            string.Join("; ", sources.Select(source =>
                $"{FormatSourceName(source.Source)}: {source.TechnicalClass ?? "Unclassified"} " +
                $"({source.Revision}, {source.Status})"));

        static string FormatProjectileDiameters(CartridgeCatalogItem cartridge)
        {
            List<string> measurements = cartridge.Sources
                                                 .Where(source => source.ProjectileDiameter is not null)
                                                 .Select(source =>
                                                 {
                                                     CartridgeProjectileDiameter diameter = source.ProjectileDiameter!;
                                                     return $"{diameter.Value:0.###} {UnitName(diameter.Unit)} " +
                                                            $"({source.Source} {source.Revision})";
                                                 })
                                                 .ToList();
            if (cartridge.UserProjectileDiameter is { } userDiameter)
            {
                measurements.Add($"{userDiameter.Value:0.###} {UnitName(userDiameter.Unit)} (user)");
            }

            if (cartridge.LegacyProjectileDiameterMetric != 0 || cartridge.LegacyProjectileDiameterImperial != 0)
            {
                measurements.Add(
                    $"{cartridge.LegacyProjectileDiameterMetric:F2} mm / {cartridge.LegacyProjectileDiameterImperial:F3} in (legacy)");
            }

            return string.Join("; ", measurements);
        }

        static string FormatStatus(CartridgeCatalogItem cartridge)
        {
            if (!cartridge.IsBundled)
            {
                return cartridge.IsActive ? "Active" : "Retired";
            }

            return cartridge.Sources.Any(source => source.Status == CartridgeSourceStatus.Current)
                ? "Current"
                : "Historical";
        }

        static string UnitName(CartridgeDiameterUnit unit) => unit switch
        {
            CartridgeDiameterUnit.Millimeter => "mm",
            CartridgeDiameterUnit.Inch => "in",
            _ => unit.ToString(),
        };

        static string FormatSourceName(CartridgeReferenceSource source) => source switch
        {
            CartridgeReferenceSource.Saami => "SAAMI",
            CartridgeReferenceSource.Cip => "C.I.P.",
            _ => source.ToString(),
        };
    }
}
