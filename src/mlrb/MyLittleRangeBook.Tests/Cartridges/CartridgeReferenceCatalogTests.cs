using System.Text.Json;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Persistence;

namespace MyLittleRangeBook.Tests.Cartridges
{
    public class CartridgeReferenceCatalogTests
    {
        [Fact]
        public async Task LoadAsync_reads_the_versioned_embedded_catalog()
        {
            CartridgeReferenceCatalog catalog =
                await CartridgeReferenceCatalogLoader.LoadAsync(TestContext.Current.CancellationToken);

            Assert.Equal(1, catalog.Version);
            Assert.Equal(287, catalog.Entries.Count);
            Assert.Equal(catalog.Entries.Count, catalog.Entries.Select(entry => entry.Id).Distinct().Count());
            Assert.All(catalog.Entries, entry =>
            {
                CartridgeSourceDesignation source = Assert.Single(entry.Sources);
                Assert.Equal(CartridgeReferenceSource.UserProvided, source.Source);
                Assert.Equal(CartridgeSourceStatus.Unverified, source.Status);
            });

            CartridgeReferenceEntry longRifle = Assert.Single(
                catalog.Entries, entry => entry.DisplayName == ".22 Long Rifle");
            Assert.Contains(longRifle.Aliases, alias => alias.Name == ".22 LR");
        }

        [Fact]
        public async Task LoadAsync_includes_the_6x45_wildcat()
        {
            CartridgeReferenceCatalog catalog =
                await CartridgeReferenceCatalogLoader.LoadAsync(TestContext.Current.CancellationToken);

            CartridgeReferenceEntry entry = Assert.Single(
                catalog.Entries, entry => entry.Aliases.Any(alias => alias.Name == "6x45"));
            Assert.Equal("6\u00D745mm", entry.DisplayName);
            Assert.Contains(entry.Aliases, alias => alias.Name == "6mm-223 Remington");
            Assert.Equal([CartridgeUseType.Rifle], entry.UseTags);

            CartridgeSourceDesignation source = Assert.Single(entry.Sources);
            Assert.Equal(0.243m, source.ProjectileDiameter?.Value);
            Assert.Equal(CartridgeDiameterUnit.Inch, source.ProjectileDiameter?.Unit);
            Assert.NotNull(source.SourceUrl);
        }

        [Theory]
        [InlineData("8mm Mauser",     "8\u00D757mm Mauser")]
        [InlineData("8x57 IS",        "8\u00D757mm Mauser")]
        [InlineData("8x57 JS",        "8\u00D757mm Mauser")]
        [InlineData(".308 Win",       ".308 Winchester")]
        [InlineData("6 x 45 (6-223)", "6\u00D745mm")]
        [InlineData(".30-06",         ".30-06 Springfield")]
        [InlineData(".44 Remington Magnum", ".44 Magnum")]
        [InlineData(".221 Fireball",  ".221 Remington Fireball")]
        [InlineData("6X47MM Lapua",   "6\u00D747mm Lapua")]
        public async Task LoadAsync_includes_an_alias_for_only_one_cartridge(string alias, string displayName)
        {
            CartridgeReferenceCatalog catalog =
                await CartridgeReferenceCatalogLoader.LoadAsync(TestContext.Current.CancellationToken);

            CartridgeReferenceEntry entry = Assert.Single(
                catalog.Entries, entry => entry.DisplayName == alias || entry.Aliases.Any(item => item.Name == alias));
            Assert.Equal(displayName, entry.DisplayName);
        }

        [Theory]
        [InlineData(".243 Winchester", new[] { CartridgeUseType.Handgun, CartridgeUseType.Rifle })]
        [InlineData(".204 Ruger",      new[] { CartridgeUseType.Rifle })]
        [InlineData(".327 Federal Magnum", new[] { CartridgeUseType.Handgun })]
        public async Task LoadAsync_includes_cartridges_from_the_hodgdon_list(string displayName,
                                                                              CartridgeUseType[] useTags)
        {
            CartridgeReferenceCatalog catalog =
                await CartridgeReferenceCatalogLoader.LoadAsync(TestContext.Current.CancellationToken);

            CartridgeReferenceEntry entry = Assert.Single(catalog.Entries, entry => entry.DisplayName == displayName);
            Assert.Equal(useTags, entry.UseTags);
            Assert.Equal("https://hodgdonreloading.com/rldc/", Assert.Single(entry.Sources).SourceUrl);
        }

        [Fact]
        public async Task LoadAsync_never_uses_a_name_for_more_than_one_cartridge()
        {
            CartridgeReferenceCatalog catalog =
                await CartridgeReferenceCatalogLoader.LoadAsync(TestContext.Current.CancellationToken);

            string[] sharedNames = catalog.Entries
                                          .SelectMany(entry => entry.Aliases.Select(alias => alias.Name)
                                                                    .Append(entry.DisplayName)
                                                                    .Select(CartridgeCatalogService.NormalizeName)
                                                                    .Distinct())
                                          .GroupBy(name => name)
                                          .Where(group => group.Count() > 1)
                                          .Select(group => group.Key)
                                          .ToArray();

            Assert.Empty(sharedNames);
        }

        [Fact]
        public void DisplayName_prefers_saami_full_name_and_falls_back_to_cip_designation()
        {
            CartridgeReferenceEntry entry = new()
            {
                Id = new MlrbId(Guid.Parse("0193a2aa-2250-7000-8000-000000000001")),
                Sources =
                [
                    new CartridgeSourceDesignation
                {
                    Source = CartridgeReferenceSource.Saami,
                    Designation = ".357 Mag.",
                    FullName = ".357 Magnum",
                    Revision = "current",
                    SourceUrl = "https://saami.org/technical-information/ansi-saami-standards",
                    Status = CartridgeSourceStatus.Current,
                },
                new CartridgeSourceDesignation
                {
                    Source = CartridgeReferenceSource.Cip,
                    Designation = "357 Mag.",
                    Revision = "current",
                    SourceUrl = "https://www.cip-bobp.org/en/tdcc",
                    Status = CartridgeSourceStatus.Current,
                },
            ],
            };

            Assert.Equal(".357 Magnum", entry.DisplayName);

            CartridgeReferenceEntry cipOnlyEntry = entry with
            {
                Sources = [entry.Sources.Single(source => source.Source == CartridgeReferenceSource.Cip)],
            };

            Assert.Equal("357 Mag.", cipOnlyEntry.DisplayName);

            CartridgeReferenceEntry userProvidedEntry = entry with
            {
                Sources =
                [
                    new CartridgeSourceDesignation
                    {
                        Source = CartridgeReferenceSource.UserProvided,
                        Designation = "User-supplied name",
                        Revision = "Unversioned input",
                        Status = CartridgeSourceStatus.Unverified,
                    },
                ],
            };

            Assert.Equal("User-supplied name", userProvidedEntry.DisplayName);
        }

        [Fact]
        public void Historical_designation_retains_its_source_and_revision()
        {
            CartridgeAlias historicalAlias = new()
            {
                Name = ".357 S&W Magnum",
                Kind = CartridgeAliasKind.Historical,
                Source = CartridgeReferenceSource.Saami,
                SourceRevision = "SAAMI-2018",
            };

            Assert.Equal(CartridgeAliasKind.Historical, historicalAlias.Kind);
            Assert.Equal(CartridgeReferenceSource.Saami, historicalAlias.Source);
            Assert.Equal("SAAMI-2018", historicalAlias.SourceRevision);
        }

        [Fact]
        public void Serialization_preserves_source_provenance_historical_aliases_and_overlapping_use_tags()
        {
            CartridgeReferenceCatalog catalog = new()
            {
                Version = 1,
                Entries =
                [
                    new CartridgeReferenceEntry
                {
                    Id = new MlrbId(Guid.Parse("0193a2aa-2250-7000-8000-000000000001")),
                    Sources =
                    [
                        new CartridgeSourceDesignation
                        {
                            Source = CartridgeReferenceSource.Saami,
                            Designation = ".357 Mag.",
                            FullName = ".357 Magnum",
                            Revision = "SAAMI-2025",
                            SourceUrl = "https://saami.org/technical-information/ansi-saami-standards",
                            Status = CartridgeSourceStatus.Current,
                            TechnicalClass = "Centerfire Pistol and Revolver",
                            ProjectileDiameter = new CartridgeProjectileDiameter
                            {
                                Value = 0.357m,
                                Unit = CartridgeDiameterUnit.Inch,
                            },
                        },
                    ],
                    Aliases =
                    [
                        new CartridgeAlias
                        {
                            Name = ".357 S&W Magnum",
                            Kind = CartridgeAliasKind.Historical,
                            Source = CartridgeReferenceSource.Saami,
                            SourceRevision = "SAAMI-2018",
                        },
                    ],
                    UseTags = [CartridgeUseType.Handgun, CartridgeUseType.Rifle],
                },
            ],
            };

            string json = JsonSerializer.Serialize(catalog, MlrbJsonSerializerContext.Default.CartridgeReferenceCatalog);
            CartridgeReferenceCatalog deserialized =
                JsonSerializer.Deserialize(json, MlrbJsonSerializerContext.Default.CartridgeReferenceCatalog)!;
            deserialized.Validate();
            CartridgeReferenceEntry entry = Assert.Single(deserialized.Entries);

            Assert.Equal(new MlrbId(Guid.Parse("0193a2aa-2250-7000-8000-000000000001")), entry.Id);
            Assert.Equal(CartridgeUseType.Handgun, entry.UseTags[0]);
            Assert.Equal(CartridgeUseType.Rifle, entry.UseTags[1]);
            Assert.Equal("SAAMI-2018", Assert.Single(entry.Aliases).SourceRevision);
            Assert.Equal(0.357m, Assert.Single(entry.Sources).ProjectileDiameter?.Value);
            Assert.Equal(CartridgeDiameterUnit.Inch, Assert.Single(entry.Sources).ProjectileDiameter?.Unit);
        }

        [Fact]
        public void Validate_rejects_duplicate_or_empty_cartridge_ids()
        {
            CartridgeReferenceEntry entry = new()
            {
                Id = new MlrbId(Guid.Parse("0193a2aa-2250-7000-8000-000000000001")),
            };
            CartridgeReferenceCatalog catalog = new()
            {
                Version = 1,
                Entries = [entry, entry],
            };

            Assert.Throws<InvalidDataException>(catalog.Validate);

            CartridgeReferenceCatalog emptyIdCatalog = new()
            {
                Version = 1,
                Entries = [entry with { Id = MlrbId.Empty }],
            };

            Assert.Throws<InvalidDataException>(emptyIdCatalog.Validate);
        }

        [Fact]
        public void Validate_rejects_multiple_revisions_for_a_source()
        {
            CartridgeSourceDesignation source = new()
            {
                Source = CartridgeReferenceSource.Saami,
                Designation = ".357 Mag.",
                Revision = "SAAMI-2025",
                SourceUrl = "https://saami.org/technical-information/ansi-saami-standards",
            };
            CartridgeReferenceCatalog catalog = new()
            {
                Version = 1,
                Entries =
                [
                    new CartridgeReferenceEntry
                {
                    Id = new MlrbId(Guid.Parse("0193a2aa-2250-7000-8000-000000000001")),
                    Sources = [source, source with { Revision = "SAAMI-2018" }],
                },
            ],
            };

            Assert.Throws<InvalidDataException>(catalog.Validate);
        }

        [Fact]
        public void Validate_requires_user_provided_sources_to_be_unverified()
        {
            CartridgeReferenceCatalog catalog = new()
            {
                Version = 1,
                Entries =
                [
                    new CartridgeReferenceEntry
                    {
                        Id = new MlrbId(Guid.Parse("0193a2aa-2250-7000-8000-000000000001")),
                        Sources =
                        [
                            new CartridgeSourceDesignation
                            {
                                Source = CartridgeReferenceSource.UserProvided,
                                Designation = "User-supplied name",
                                Revision = "Unversioned input",
                                Status = CartridgeSourceStatus.Current,
                            },
                        ],
                    },
                ],
            };

            Assert.Throws<InvalidDataException>(catalog.Validate);
        }
    }
}