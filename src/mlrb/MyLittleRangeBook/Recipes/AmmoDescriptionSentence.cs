using Fisher;
using Fisher.Projections;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using Weasel.Core.Identity;
using Weasel.Core.Sequences;

namespace MyLittleRangeBook.Recipes
{
    public partial class AmmoDescriptionProjection : EventProjection
    {
        const string UPSERT_FIREARM_AMMO_DESCRIPTIONS_SQL = """
                                                            INSERT INTO firearm_ammo_descriptions (id, firearm_name, ammo_description)
                                                            VALUES (?, ?, ?)
                                                            ON CONFLICT(id) DO UPDATE SET
                                                                firearm_name = EXCLUDED.firearm_name,
                                                                ammo_description = EXCLUDED.ammo_description;
                                                            """;

        AmmoDescriptionSentence Create(FirearmUsedAmmo evt)
        {
            string ammo = evt.AmmoDescription ?? "Unknown";
            return new AmmoDescriptionSentence(CreateAmmoDescriptionId(evt.FirearmName, ammo),
                                               ammo,
                                               evt.CorrelationId,
                                               evt.CausationId
                                              );
        }

        AmmoDescriptionSentence Create(FirearmUsedAtRange evt)
        {
            string ammo = evt.AmmoDescription ?? "Unknown";
            return new AmmoDescriptionSentence(CreateAmmoDescriptionId(evt.FirearmName, ammo),
                                               ammo,
                                               evt.CorrelationId,
                                               evt.CausationId
                                              );
        }

        /// <summary>
        ///     Creates a unique ID for an ammo description based on its name and the firearm it's associated with.
        ///     The firearm name is normalized, so different spellings of one firearm share an ID.
        /// </summary>
        /// <remarks>These IDs use the Unix epoch as a fixed UUID v7 timestamp.</remarks>
        /// <param name="firearmName"></param>
        /// <param name="ammoDescription"></param>
        /// <returns></returns>
        string CreateAmmoDescriptionId(string firearmName, string ammoDescription)
        {
            string s  = $"{Firearm.NormalizeName(firearmName)}->{ammoDescription}";
            string id = MlrbId.FromString(s, DateTimeOffset.UnixEpoch).ToUlidString();
            return id;
        }

        public void Project(FirearmUsedAtRange @event, IDocumentSession ops)
        {
            AmmoDescriptionSentence x = Create(@event);
            Store(x, @event.FirearmName, ops);
        }

        public void Project(FirearmUsedAmmo @event, IDocumentSession ops)
        {
            AmmoDescriptionSentence x = Create(@event);
            Store(x, @event.FirearmName, ops);
        }

        public void Project(SimpleRangeSessionCreatedFromGui @event, IDocumentSession ops)
        {
            if (string.IsNullOrWhiteSpace(@event.AmmoDescription))
            {
                return;
            }

            AmmoDescriptionSentence x = Create(@event.FirearmName,
                                               @event.AmmoDescription,
                                               @event.CorrelationId,
                                               @event.CausationId);
            Store(x, @event.FirearmName, ops);
        }

        public void Project(SimpleRangeSessionCreatedFromCli @event, IDocumentSession ops)
        {
            if (string.IsNullOrWhiteSpace(@event.AmmoDescription))
            {
                return;
            }

            AmmoDescriptionSentence x = Create(@event.FirearmName,
                                               @event.AmmoDescription,
                                               @event.CorrelationId,
                                               @event.CausationId);
            Store(x, @event.FirearmName, ops);
        }

        AmmoDescriptionSentence Create(string firearmName,
                                       string ammoDescription,
                                       Guid correlationId,
                                       Guid causationId) =>
            new(CreateAmmoDescriptionId(firearmName, ammoDescription),
                ammoDescription,
                correlationId,
                causationId);

        void Store(AmmoDescriptionSentence sentence, string firearmName, IDocumentSession ops)
        {
            ops.QueueSqlCommand(UPSERT_FIREARM_AMMO_DESCRIPTIONS_SQL,
                                sentence.Id,
                                firearmName.Trim(),
                                sentence.AmmoDescription);
            ops.Store(sentence);
        }
    }


    public class AmmoDescriptionIdGenerator : IIdentification<AmmoDescriptionSentence, string>
    {
        const  string NAMESPACE = "ammo-description";
        public string Identity(AmmoDescriptionSentence document) =>
            DeterministicUlid.MlrbIdFromString(document.Id, NAMESPACE).ToUlidString();

        public string AssignIfMissing(AmmoDescriptionSentence document, ISequenceSource sequences)
        {
            if (string.IsNullOrWhiteSpace(document.Id))
            {
                return DeterministicUlid.MlrbIdFromString(document.AmmoDescription, NAMESPACE).ToUlidString();
            }

            return document.Id;
        }
    }

    /// <summary>
    ///     This document is a "summary" of all the ammo descriptions - a free-text format of a reloading recipe.
    /// </summary>
    /// <param name="FirearmName"></param>
    /// <param name="AmmoDescription"></param>
    public readonly record struct AmmoDescriptionSentence(
        string Id,
        string AmmoDescription,
        Guid   CorrelationId,
        Guid   CausationId);
}