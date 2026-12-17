using Dapper;
using Fisher;
using Fisher.Linq;
using JasperFx.Events.Projections;
using FluentResults;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.Sqlite;
using Shouldly;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class RangeSessionImageEventTests
    {
        [Fact]
        public async Task AddImageAsync_StoresBlobAndAppendsImageEventToSessionStream()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-image-{Guid.CreateVersion7():N}.db");
            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Pooling = false
            }.ToString();

            try
            {
                await using DocumentStore store = DocumentStore.For(options =>
                {
                    options.Connection(connectionString);
                    options.Schema.For<SimpleRangeSession>().UseNumericRevisions();
                    options.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
                });
                await store.ApplyAllConfiguredChangesToDatabaseAsync();

                await using (SqliteConnection connection = new(connectionString))
                {
                    await connection.ExecuteAsync(
                        "CREATE TABLE range_session_images (image_id TEXT NOT NULL PRIMARY KEY, image_data BLOB NOT NULL);");
                }

                Guid rangeSessionId = Guid.CreateVersion7();
                SimpleRangeSessionCreatedFromGui createEvent = new(rangeSessionId,
                                                                    rangeSessionId,
                                                                    rangeSessionId,
                                                                    new DateOnly(2026, 12, 13),
                                                                    "Rifle",
                                                                    "North Range",
                                                                    10,
                                                                    null,
                                                                    null,
                                                                    DateTimeOffset.UtcNow);
                await using (IDocumentSession createSession = store.IdentitySession())
                {
                    createSession.Events.StartStream<SimpleRangeSession>(rangeSessionId, createEvent);
                    await createSession.SaveChangesAsync();
                }

                byte[] imageBytes = [1, 2, 3, 4, 5];
                await using (IDocumentSession imageSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(imageSession, Substitute.For<ILogger>());
                    Result<SimpleRangeSessionImageAdded> result = await writer.AddImageAsync(
                        rangeSessionId,
                        "C:\\targets\\target.jpg",
                        "image/jpeg",
                        imageBytes);

                    result.IsSuccess.ShouldBeTrue(string.Join(Environment.NewLine,
                                                              result.Errors.Select(error => error.Message)));
                    (result.Value.ImageId.ToByteArray()[7] & 0xF0).ShouldBe((byte)0x70);
                    result.Value.RangeSessionId.ShouldBe(rangeSessionId);
                    result.Value.CorrelationId.ShouldBe(rangeSessionId);
                    result.Value.CausationId.ShouldBe(rangeSessionId);
                    result.Value.OriginalFileName.ShouldBe("target.jpg");
                    result.Value.MediaType.ShouldBe("image/jpeg");
                    result.Value.ByteLength.ShouldBe(imageBytes.LongLength);
                    result.Value.ContentHash.ShouldBe(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(imageBytes)));
                }

                await using IQuerySession query = store.QuerySession();
                SimpleRangeSession rangeSession = (await query.Query<SimpleRangeSession>()
                    .Where(session => session.Id == rangeSessionId)
                    .ToListAsync()).Single();
                rangeSession.Images.Count.ShouldBe(1);
                rangeSession.Images[0].OriginalFileName.ShouldBe("target.jpg");
                rangeSession.Images[0].MediaType.ShouldBe("image/jpeg");
                rangeSession.Images[0].ByteLength.ShouldBe(imageBytes.LongLength);

                SqliteHelper sqliteHelper = new(Substitute.For<ILogger>(), connectionString);
                SqliteImageAssetStore imageAssetStore = new(sqliteHelper, Substitute.For<ILogger>());
                Result<byte[]> storedImage = await imageAssetStore.GetAsync(rangeSession.Images[0].ImageId);
                storedImage.IsSuccess.ShouldBeTrue();
                storedImage.Value.ShouldBe(imageBytes);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }
    }
}