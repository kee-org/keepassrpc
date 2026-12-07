using System;
using System.Collections.Generic;
using System.Linq;
using KeePassLib;
using KeePassLib.Collections;
using KeePassLib.Security;
using KeePassLib.Utility;
using KeePassRPC.Models;
using KeePassRPC.Models.DataExchange;
using KeePassRPC.Models.DataExchange.V2;
using KeePassRPC.Models.Persistent;
using KeePassRPC.Models.Shared;

namespace KeePassRPC
{
    public partial class KeePassRPCService
    {
        #region Utility functions to convert between KeePassRPC object schema and KeePass schema

        // abortIfHidden: true = return null when the entry carries a Hide matcher (hidden from Kee).
        // Callers must pass abortIfHidden and urlRequired explicitly.
        private LightEntry2 GetEntry2FromPwEntry(PwEntry pwe, int matchAccuracy, bool fullDetails, PwDatabase db,
            bool abortIfHidden, bool urlRequired)
        {
            EntryConfigv2 conf = pwe.GetKPRPCConfigNormalised(db.GetKPRPCConfig().DefaultMatchAccuracy);
            if (conf == null)
                return null;
            return GetEntry2FromPwEntry(pwe, conf, matchAccuracy, fullDetails, db, abortIfHidden, urlRequired);
        }

        private LightEntry2 GetEntry2FromPwEntry(PwEntry pwe, EntryConfigv2 conf, int matchAccuracy, bool fullDetails,
            PwDatabase db, bool abortIfHidden, bool urlRequired)
        {
            var fields = new List<ResolvedField>();
            var urls = new List<string>();
            string usernameValue = "";
            string usernameName = "";

            if (!string.IsNullOrEmpty(pwe.Strings.ReadSafe("URL")))
            {
                urls.Add(pwe.Strings.ReadSafe("URL"));
            }

            // Hide always blocks if matcher is even present
            if (abortIfHidden && EntryVisibility.IsHiddenFromClient(conf))
                return null;

            if (conf.AltUrls != null)
                urls.AddRange(conf.AltUrls);

            bool dbDefaultPlaceholderHandlingEnabled =
                db.GetKPRPCConfig().DefaultPlaceholderHandling == PlaceholderHandling.Enabled;

            foreach (Field field in conf.Fields ?? new Field[0])
            {
                if (field == null)
                    continue;
                if (!fullDetails && field.ValuePath != PwDefs.UserNameField)
                    continue;

                var fieldPlaceholderHandling = field.PlaceholderHandling.GetValueOrDefault(PlaceholderHandling.Default);
                bool enablePlaceholders = fieldPlaceholderHandling == PlaceholderHandling.Enabled ||
                                          (fieldPlaceholderHandling == PlaceholderHandling.Default &&
                                           dbDefaultPlaceholderHandlingEnabled);

                // Raw values are returned without compiling, so they must be filtered here
                string rawValue = SecretFieldGuard.FilterRawValue(pwe, field.Value);
                string ffValue = field.ValuePath == "."
                    ? rawValue
                    : _keePassRpcPlugin.GetPwEntryString(pwe, field.ValuePath, db);

                string derefValue = enablePlaceholders
                    ? _keePassRpcPlugin.GetPwEntryStringFromDereferencableValue(pwe, ffValue, db)
                    : ffValue;

                if (fullDetails)
                {
                    if (!string.IsNullOrEmpty(ffValue))
                    {
                        fields.Add(new ResolvedField
                        {
                            ResolvedValue = derefValue,
                            ValuePath = field.ValuePath,
                            Value = rawValue,
                            Uuid = field.Uuid,
                            MatcherConfigs = field.MatcherConfigs != null
                                ? field.MatcherConfigs.Where(mc => mc != null).ToArray()
                                : new FieldMatcherConfig[0],
                            PlaceholderHandling = field.PlaceholderHandling,
                            Name = field.Name,
                            Page = field.Page,
                            Type = field.Type
                        });
                    }
                }
                else
                {
                    usernameName = !string.IsNullOrWhiteSpace(field.Name) ? field.Name : "username";
                    usernameValue = derefValue;
                }
            }

            Icon icon = _iconConverter.iconToDto(ClientMetadata, pwe.CustomIconUuid, pwe.IconId);
            string expiryTime = EntryExpiry.ToDtoValue(pwe.Expires, pwe.ExpiryTime);

            // Read-only: the HIBP Offline Check plugin's status field is interpreted, never written
            bool? passwordLeaked;
            int? passwordLeakCount;
            HibpStatus.ReadEntry(pwe,
                _host.CustomConfig.GetString(HibpStatus.ColumnNameConfigKey, HibpStatus.DefaultColumnName),
                _host.CustomConfig.GetString(HibpStatus.InsecureTextConfigKey, HibpStatus.DefaultPwnedText),
                _host.CustomConfig.GetString(HibpStatus.SecureTextConfigKey, HibpStatus.DefaultSecureText),
                out passwordLeaked, out passwordLeakCount);

            if (fullDetails)
            {
                string realm = "";
                if (!string.IsNullOrEmpty(conf.HttpRealm))
                    realm = conf.HttpRealm;

                var temp = fields.ToArray();
                var mc = (ClientMetadata != null && ClientMetadata.Features != null &&
                          ClientMetadata.Features.Contains("KPRPC_FEATURE_ENTRY_CLIENT_MATCHERS"))
                    ? (conf.MatcherConfigs != null
                        ? conf.MatcherConfigs.Where(m => m != null).ToArray()
                        : null)
                    : null;
                var fullEntry = new Entry2(
                    urls.ToArray(), realm,
                    pwe.Strings.ReadSafe(PwDefs.TitleField), temp,
                    conf.Behaviour,
                    MemUtil.ByteArrayToHexString(pwe.Uuid.UuidBytes),
                    GetGroup2FromPwGroup(pwe.ParentGroup), icon,
                    GetDatabase2FromPwDatabase(db, false, true, urlRequired), matchAccuracy, mc,
                    conf.AuthenticationMethods, expiryTime);
                fullEntry.PasswordLeaked = passwordLeaked;
                fullEntry.PasswordLeakCount = passwordLeakCount;
                return fullEntry;
            }

            var lightEntry = new LightEntry2(urls.ToArray(),
                pwe.Strings.ReadSafe(PwDefs.TitleField),
                MemUtil.ByteArrayToHexString(pwe.Uuid.UuidBytes),
                icon, usernameName, usernameValue, conf.AuthenticationMethods, expiryTime);
            lightEntry.PasswordLeaked = passwordLeaked;
            lightEntry.PasswordLeakCount = passwordLeakCount;
            return lightEntry;
        }

        private Group2 GetGroup2FromPwGroup(PwGroup pwg)
        {
            Icon icon = _iconConverter.iconToDto(ClientMetadata, pwg.CustomIconUuid, pwg.IconId);
            return new Group2(pwg.Name, MemUtil.ByteArrayToHexString(pwg.Uuid.UuidBytes),
                icon, pwg.GetFullPath("/", false));
        }

        private Database2 GetDatabase2FromPwDatabase(PwDatabase pwd, bool fullDetail, bool noDetail, bool urlRequired)
        {
            try
            {
                if (fullDetail && noDetail)
                    throw new ArgumentException("Don't be silly");

                PwGroup pwg = GetRootPwGroup(pwd);
                Group2 rt = GetGroup2FromPwGroup(pwg);
                if (fullDetail)
                    rt.ChildEntries = (Entry2[])GetChildEntries2(pwd, pwg, fullDetail, urlRequired);
                else if (!noDetail)
                    rt.ChildLightEntries = GetChildEntries2(pwd, pwg, fullDetail, urlRequired);

                if (!noDetail)
                    rt.ChildGroups = GetChildGroups2(pwd, pwg, true, fullDetail);

                // Can just send a null icon if we know the client can get it elsewhere
                var icon = (ClientMetadata != null && ClientMetadata.Features != null &&
                            ClientMetadata.Features.Contains("KPRPC_FEATURE_ICON_REFERENCES"))
                    ? null
                    : new Icon
                    {
                        Base64 = IconCache<string>.GetIconEncoding(pwd.IOConnectionInfo.Path) ?? ""
                    };

                return new Database2(pwd.Name, pwd.IOConnectionInfo.Path, rt,
                    (pwd == _host.Database) ? true : false, icon);
            }
            catch (Exception ex)
            {
                if (_keePassRpcPlugin.logger != null)
                    _keePassRpcPlugin.logger.WriteLine("Failed to parse database. Exception: " + ex);
                return null;
            }
        }

        /// <returns>true if the entry's icon was set from a usable icon in the DTO; false if the DTO
        /// had no icon or it could not be decoded (the entry then keeps the default icon)</returns>
        private bool setPwEntryFromEntry2(PwEntry pwe, Entry2 entry, PwDatabase db)
        {
            // The entry is written to this database, so its settings and memory protection apply
            PwDatabase targetDb = db ?? _host.Database;
            EntryConfigv2 conf =
                (new EntryConfigv1(targetDb.GetKPRPCConfig().DefaultMatchAccuracy))
                .ConvertToV2(new GuidService());
            IGuidService guidService = new GuidService();

            if (entry.Fields != null)
            {
                foreach (ResolvedField incomingField in entry.Fields)
                {
                    if (incomingField == null)
                        continue;

                    if (incomingField.ValuePath == PwDefs.PasswordField)
                    {
                        pwe.Strings.Set(PwDefs.PasswordField,
                            new ProtectedString(targetDb.MemoryProtection.ProtectPassword, incomingField.Value));
                    }
                    else if (incomingField.ValuePath == PwDefs.UserNameField)
                    {
                        pwe.Strings.Set(PwDefs.UserNameField,
                            new ProtectedString(targetDb.MemoryProtection.ProtectUserName, incomingField.Value));
                    }
                }
            }

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, guidService);

            List<string> altUrls = new List<string>();
            string[] incomingUrls = entry.Urls ?? new string[0];

            for (int i = 0; i < incomingUrls.Length; i++)
            {
                string url = incomingUrls[i];
                if (i == 0)
                {
                    // We can't use the framework Uri.Port property here because
                    // we are interested in whether it is explicit or not - the 
                    // Port property returns the default port for a protocol if 
                    // one is not explicitly included in the URL
                    URLSummary urlsum = URLSummary.FromURL(url);

                    // Require more strict default matching for entries that come
                    // with a port configured (user can override in the rare case
                    // that they want the loose domain-level matching)
                    if (!string.IsNullOrEmpty(urlsum.Port))
                    {
                        var mc = conf.MatcherConfigs.First(emc => emc.MatcherType == EntryMatcherType.Url);
                        mc.UrlMatchMethod = MatchAccuracyMethod.Hostname;
                    }

                    pwe.Strings.Set("URL", new ProtectedString(targetDb.MemoryProtection.ProtectUrl, url ?? ""));
                }
                else
                    altUrls.Add(url);
            }

            conf.AltUrls = altUrls.ToArray();
            conf.HttpRealm = string.IsNullOrEmpty(entry.Realm) ? null : entry.Realm;
            conf.Version = 2;

            // Set some of the string fields
            pwe.Strings.Set(PwDefs.TitleField,
                new ProtectedString(targetDb.MemoryProtection.ProtectTitle, entry.Title ?? ""));

            // update the icon for this entry (in most cases we'll 
            // just detect that it is the same standard icon as before)
            PwUuid customIconUuid = PwUuid.Zero;
            PwIcon iconId = PwIcon.Key;
            bool iconApplied = false;
            if (entry.Icon != null
                && _iconConverter.dtoToIcon(ClientMetadata, targetDb, entry.Icon, ref customIconUuid, ref iconId))
            {
                if (ReferenceEquals(customIconUuid, PwUuid.Zero))
                    pwe.IconId = iconId;
                else
                    pwe.CustomIconUuid = customIconUuid;
                iconApplied = true;
            }

            pwe.SetKPRPCConfig(conf);
            return iconApplied;
        }

        #endregion

        /// <summary>
        /// Returns a list of every entry contained within a group (not recursive)
        /// </summary>
        /// <param name="pwd">the database to search in</param>
        /// <param name="group">the group to search in</param>
        /// <param name="fullDetails">true = all details; false = some details ommitted (e.g. password)</param>
        /// <param name="urlRequired">true = URL field must exist for a child entry to be returned, false = all entries are returned</param>
        /// <returns>the list of every entry directly inside the group.</returns>
        private LightEntry2[] GetChildEntries2(PwDatabase pwd, PwGroup group, bool fullDetails, bool urlRequired)
        {
            List<Entry2> allEntries = new List<Entry2>();
            List<LightEntry2> allLightEntries = new List<LightEntry2>();

            if (group != null)
            {
                PwObjectList<PwEntry> output;
                output = group.GetEntries(false);

                foreach (PwEntry pwe in output)
                {
                    if (EntryIsInRecycleBin(pwe, pwd))
                        continue; // ignore if it's in the recycle bin

                    if (urlRequired && string.IsNullOrEmpty(pwe.Strings.ReadSafe("URL")))
                        continue;
                    if (fullDetails)
                    {
                        Entry2 kpe = (Entry2)GetEntry2FromPwEntry(pwe, MatchAccuracy.None, true, pwd,
                            abortIfHidden: true, urlRequired: true);
                        if (kpe != null) // is null if entry is marked as hidden from KPRPC
                            allEntries.Add(kpe);
                    }
                    else
                    {
                        LightEntry2 kpe = GetEntry2FromPwEntry(pwe, MatchAccuracy.None, false, pwd,
                            abortIfHidden: true, urlRequired: true);
                        if (kpe != null) // is null if entry is marked as hidden from KPRPC
                            allLightEntries.Add(kpe);
                    }
                }

                if (fullDetails)
                {
                    allEntries.Sort(delegate(Entry2 e1, Entry2 e2) { return e1.Title.CompareTo(e2.Title); });
                    return allEntries.ToArray();
                }

                allLightEntries.Sort(delegate(LightEntry2 e1, LightEntry2 e2)
                {
                    return e1.Title.CompareTo(e2.Title);
                });
                return allLightEntries.ToArray();
            }

            return null;
        }

        /// <summary>
        /// Returns a list of every group contained within a group
        /// </summary>
        /// <param name="group">the unique ID of the group we're interested in.</param>
        /// <param name="complete">true = recursive, including Entries too (direct child entries are not included)</param>
        /// <param name="fullDetails">true = all details; false = some details ommitted (e.g. password)</param>
        /// <returns>the list of every group directly inside the group.</returns>
        private Group2[] GetChildGroups2(PwDatabase pwd, PwGroup group, bool complete, bool fullDetails)
        {
            List<Group2> allGroups = new List<Group2>();

            if (pwd == null || group == null)
            {
                return null;
            }

            PwObjectList<PwGroup> output;
            output = group.Groups;

            foreach (PwGroup pwg in output)
            {
                if (pwd.RecycleBinUuid.Equals(pwg.Uuid))
                    continue; // ignore if it's the recycle bin

                Group2 kpg = GetGroup2FromPwGroup(pwg);

                if (complete)
                {
                    kpg.ChildGroups = GetChildGroups2(pwd, pwg, true, fullDetails);
                    if (fullDetails)
                        kpg.ChildEntries = (Entry2[])GetChildEntries2(pwd, pwg, fullDetails, true);
                    else
                        kpg.ChildLightEntries = GetChildEntries2(pwd, pwg, fullDetails, true);
                }

                allGroups.Add(kpg);
            }

            allGroups.Sort(delegate(Group2 g1, Group2 g2) { return g1.Title.CompareTo(g2.Title); });
            return allGroups.ToArray();
        }
    }
}