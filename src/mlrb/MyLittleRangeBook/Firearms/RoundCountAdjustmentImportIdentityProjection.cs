using Fisher;
using Fisher.Projections;
using JasperFx.Events;

namespace MyLittleRangeBook.Firearms
{
    public sealed class RoundCountAdjustmentImportIdentity
    {
        public Guid Id { get; set; }
    }

    public sealed partial class RoundCountAdjustmentImportIdentityProjection : EventProjection
    {
        public void Project(IEvent<FirearmRoundCountAltered> firearmEvent, IDocumentSession session) =>
            session.Store(new RoundCountAdjustmentImportIdentity { Id = firearmEvent.Id });
    }
}