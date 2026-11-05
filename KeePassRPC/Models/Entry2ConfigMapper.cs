using System;
using System.Collections.Generic;
using System.Linq;
using KeePassRPC.Models.DataExchange.V2;
using KeePassRPC.Models.Persistent;
using KeePassRPC.Models.Shared;

namespace KeePassRPC.Models
{
    /// <summary>
    /// The host-free part of converting an incoming v2 Entry into a stored EntryConfigv2.
    /// Kept separate from KeePassRPCService so it can be unit tested without a KeePass host.
    /// </summary>
    public static class Entry2ConfigMapper
    {
        /// <summary>
        /// Copies the fields, behaviour and authentication methods from an incoming entry into a config.
        /// Null behaviour or authentication methods leave the config's existing values alone.
        /// </summary>
        public static void ApplyEntry2ToConfig(EntryConfigv2 conf, Entry2 entry, IGuidService guids)
        {
            var fields = new List<Field>();
            if (entry.Fields != null)
            {
                foreach (ResolvedField incomingField in entry.Fields)
                {
                    if (incomingField == null)
                        continue;
                    fields.Add(ToStoredField(incomingField, guids));
                }
            }
            conf.Fields = fields.ToArray();

            if (entry.Behaviour != null)
                conf.Behaviour = entry.Behaviour;
            if (entry.AuthenticationMethods != null)
                conf.AuthenticationMethods = entry.AuthenticationMethods;
        }

        private static Field ToStoredField(ResolvedField incomingField, IGuidService guids)
        {
            var field = new Field
            {
                Name = incomingField.Name,
                Page = Math.Max(incomingField.Page, 1),
                ValuePath = incomingField.ValuePath,
                Uuid = string.IsNullOrEmpty(incomingField.Uuid)
                    ? Convert.ToBase64String(guids.NewGuid().ToByteArray())
                    : incomingField.Uuid,
                Type = incomingField.Type,
                MatcherConfigs = incomingField.MatcherConfigs != null
                    ? incomingField.MatcherConfigs.Where(mc => mc != null).ToArray()
                    : new FieldMatcherConfig[0],
                Value = incomingField.ValuePath == "." ? incomingField.Value : null
            };

            // Default is stored as null, matching buttonFieldAdd_Click and EntryConfigv1.ConvertFields
            if (incomingField.PlaceholderHandling == PlaceholderHandling.Default)
                field.PlaceholderHandling = null;
            else
                field.PlaceholderHandling = incomingField.PlaceholderHandling;

            return field;
        }
    }
}
