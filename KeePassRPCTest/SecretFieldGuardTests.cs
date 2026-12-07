using System;
using KeePassLib;
using KeePassLib.Collections;
using KeePassLib.Security;
using KeePassLib.Utility;
using KeePassRPC;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class SecretFieldGuardTests
    {
        // Fake P-256 PKCS#8 key. Not a real key, but shaped like one.
        private const string KeyBody1 = "MIGHAgEAMBMGByqGSM49AgEGCCqGSM49AwEHBG0wawIBAQQgT3kP2vFakeKeyBodyOnlyForTests";
        private const string KeyBody2 = "xQ1dN8mZ4rLpW0sVbYc7HtJkE2uGaRoFiMnBvCzXlKqAeSdTgPjUhIyOwNfDrMbV";
        private const string KeyBody3 = "3ZtEaYgQ8wLsNxRvCpHjKmBdFuGoIlTe0QnSyWiAbDcPzVkOXJhMrLqUfEtBgCsw";
        private const string KeyBody = KeyBody1 + KeyBody2 + KeyBody3;

        private const string KeyName = "KPEX_PASSKEY_PRIVATE_KEY_PEM";
        private const string Pem = "-----BEGIN PRIVATE KEY-----\n" + KeyBody1 + "\n" + KeyBody2 + "\n" + KeyBody3 +
                                   "\n-----END PRIVATE KEY-----";

        private static PwDatabase NewDatabase()
        {
            PwDatabase db = new PwDatabase();
            db.RootGroup = new PwGroup(true, true);
            return db;
        }

        private static PwEntry NewEntry(string title, string userName, string password)
        {
            PwEntry pwe = new PwEntry(true, true);
            pwe.Strings.Set(PwDefs.TitleField, new ProtectedString(false, title));
            pwe.Strings.Set(PwDefs.UserNameField, new ProtectedString(false, userName));
            pwe.Strings.Set(PwDefs.PasswordField, new ProtectedString(true, password));
            return pwe;
        }

        private static PwEntry NewEntryWithKey(string title)
        {
            PwEntry pwe = NewEntry(title, "alice", "not-the-key");
            pwe.Strings.Set(KeyName, new ProtectedString(true, Pem));
            pwe.Strings.Set("KPEX_PASSKEY_CREDENTIAL_ID", new ProtectedString(false, "cred-123"));
            return pwe;
        }

        private static string Hex(PwEntry pwe)
        {
            return MemUtil.ByteArrayToHexString(pwe.Uuid.UuidBytes);
        }

        // KeePass asks the user to confirm {REF:...P} resolution by default. The test host has no
        // UI, so the confirmation is switched off for the duration of the call and then restored.
        private static string CompileWithRefs(PwEntry pwe, string template, PwDatabase db)
        {
            bool previous = KeePass.Program.Config.UI.ShowRefPPlhConfirmDialog;
            KeePass.Program.Config.UI.ShowRefPPlhConfirmDialog = false;
            try
            {
                return SecretFieldGuard.SafeCompile(pwe, template, db);
            }
            finally
            {
                KeePass.Program.Config.UI.ShowRefPPlhConfirmDialog = previous;
            }
        }

        // ---- ReadEntryString ----

        [Test]
        public void F03_ReadEntryString_PrivateKey_ReturnsEmpty()
        {
            PwEntry pwe = NewEntryWithKey("Site");
            Assert.AreEqual("", SecretFieldGuard.ReadEntryString(pwe, KeyName));
        }

        [Test]
        public void F03_ReadEntryString_PrivateKeyMixedCase_ReturnsEmpty()
        {
            PwEntry pwe = NewEntryWithKey("Site");
            Assert.AreEqual("", SecretFieldGuard.ReadEntryString(pwe, "kpex_passkey_private_key_pem"));
        }

        [Test]
        public void F03_ReadEntryString_OtherPasskeyFields_ReadNormally()
        {
            PwEntry pwe = NewEntryWithKey("Site");
            Assert.AreEqual("cred-123", SecretFieldGuard.ReadEntryString(pwe, "KPEX_PASSKEY_CREDENTIAL_ID"));
        }

        [Test]
        public void F03_ReadEntryString_OrdinaryFields_ReadNormally()
        {
            PwEntry pwe = NewEntryWithKey("Site");
            pwe.Strings.Set("Other", new ProtectedString(false, "value"));
            Assert.AreEqual("value", SecretFieldGuard.ReadEntryString(pwe, "Other"));
            Assert.AreEqual("Site", SecretFieldGuard.ReadEntryString(pwe, PwDefs.TitleField));
            Assert.AreEqual("", SecretFieldGuard.ReadEntryString(pwe, "Missing"));
        }

        [Test]
        public void IsPrivateKeyFieldName_NullAndUnrelatedNames()
        {
            Assert.IsFalse(SecretFieldGuard.IsPrivateKeyFieldName(null));
            Assert.IsFalse(SecretFieldGuard.IsPrivateKeyFieldName("KPEX_PASSKEY_USERNAME"));
            Assert.IsTrue(SecretFieldGuard.IsPrivateKeyFieldName("KPEX_PASSKEY_PRIVATE_KEY_PEM"));
        }

        // ---- V2-C6: every KPEX_PASSKEY_PRIVATE* name is a secret ----

        private const string PrfSecretName = "KPEX_PASSKEY_PRIVATE_PRF_SECRET";

        // Long enough for the 40-character window check to apply.
        private const string PrfSecretValue = "prf-secret-value-0123456789abcdefghijklmnopqrstuvwxyz";

        private static PwEntry NewEntryWithSecret(string secretName)
        {
            PwEntry pwe = NewEntry("Site", "alice", "not-the-secret");
            pwe.Strings.Set(secretName, new ProtectedString(true, PrfSecretValue));
            pwe.Strings.Set("KPEX_PASSKEY_USERNAME", new ProtectedString(false, "passkey-user"));
            pwe.Strings.Set("KPEX_PASSKEY_CREDENTIAL_ID", new ProtectedString(false, "cred-123"));
            return pwe;
        }

        [Test]
        public void V2C6_IsPrivateKeyFieldName_SecretNames_AreBlocked()
        {
            Assert.IsTrue(SecretFieldGuard.IsPrivateKeyFieldName(PrfSecretName));
            Assert.IsTrue(SecretFieldGuard.IsPrivateKeyFieldName("kpex_passkey_private_prf_secret"));
            Assert.IsTrue(SecretFieldGuard.IsPrivateKeyFieldName("KPEX_PASSKEY_PRIVATEX"));
            Assert.IsFalse(SecretFieldGuard.IsPrivateKeyFieldName("KPEX_PASSKEY_USERNAME"));
            Assert.IsFalse(SecretFieldGuard.IsPrivateKeyFieldName("KPEX_PASSKEY_CREDENTIAL_ID"));
        }

        [TestCase("KPEX_PASSKEY_PRIVATE_PRF_SECRET")]
        [TestCase("kpex_passkey_private_prf_secret")]
        [TestCase("KPEX_PASSKEY_PRIVATEX")]
        public void V2C6_ReadEntryString_SecretNames_ReturnEmpty(string name)
        {
            PwEntry pwe = NewEntryWithSecret(name);
            Assert.AreEqual("", SecretFieldGuard.ReadEntryString(pwe, name));
        }

        [Test]
        public void V2C6_ReadEntryString_NonSecretPasskeyFields_ReadNormally()
        {
            PwEntry pwe = NewEntryWithSecret(PrfSecretName);
            Assert.AreEqual("passkey-user", SecretFieldGuard.ReadEntryString(pwe, "KPEX_PASSKEY_USERNAME"));
            Assert.AreEqual("cred-123", SecretFieldGuard.ReadEntryString(pwe, "KPEX_PASSKEY_CREDENTIAL_ID"));
        }

        [TestCase("{S:KPEX_PASSKEY_PRIVATE_PRF_SECRET}")]
        [TestCase("{s:kpex_passkey_private_prf_secret}")]
        [TestCase("{T-CONV:/{S:KPEX_PASSKEY_PRIVATE_PRF_SECRET}/Base64/}")]
        [TestCase("{T-CONV:/{S:KPEX_PASSKEY_PRIVATE_PRF_SECRET}/Upper/}")]
        public void V2C6_SafeCompile_PlaceholderNamingSecret_ReturnsEmpty(string template)
        {
            PwEntry pwe = NewEntryWithSecret(PrfSecretName);
            Assert.AreEqual("", SecretFieldGuard.SafeCompile(pwe, template, NewDatabase()));
        }

        [TestCase("KPEX_PASSKEY_PRIVATEX")]
        [TestCase("KPEX_PASSKEY_PRIVATE")]
        public void V2C6_SafeCompile_PrefixOnlyNames_ReturnEmpty(string name)
        {
            PwEntry pwe = NewEntryWithSecret(name);
            Assert.AreEqual("", SecretFieldGuard.SafeCompile(pwe, "{S:" + name + "}", NewDatabase()));
        }

        [Test]
        public void V2C6_SafeCompile_AliasOfSecret_CannotRevealIt()
        {
            PwEntry pwe = NewEntryWithSecret(PrfSecretName);
            pwe.Strings.Set("Alias", new ProtectedString(false, "{S:KPEX_PASSKEY_PRIVATE_PRF_SECRET}"));
            Assert.AreEqual("", SecretFieldGuard.SafeCompile(pwe, "{S:Alias}", NewDatabase()));

            string transformed = SecretFieldGuard.SafeCompile(pwe, "{T-CONV:/{S:Alias}/Base64/}", NewDatabase());
            Assert.IsFalse(transformed.Contains(PrfSecretValue.Substring(0, 20)));
        }

        [Test]
        public void V2C6_SafeCompile_OutputContainingSecretValue_ReturnsEmpty()
        {
            // The output filter uses the wider prefix, so the value of a secret with any name is caught.
            PwEntry pwe = NewEntryWithSecret(PrfSecretName);
            pwe.Strings.Set("Notes2", new ProtectedString(false, PrfSecretValue));
            Assert.AreEqual("", SecretFieldGuard.SafeCompile(pwe, "{S:Notes2}", NewDatabase()));
        }

        [Test]
        public void V2C6_FilterRawValue_SecretNamesAndValue_ReturnEmpty()
        {
            PwEntry pwe = NewEntryWithSecret(PrfSecretName);
            Assert.AreEqual("", SecretFieldGuard.FilterRawValue(pwe, "{S:KPEX_PASSKEY_PRIVATE_PRF_SECRET}"));
            Assert.AreEqual("", SecretFieldGuard.FilterRawValue(pwe, "kpex_passkey_private_prf_secret"));
            Assert.AreEqual("", SecretFieldGuard.FilterRawValue(pwe, PrfSecretValue));
        }

        [Test]
        public void V2C6_NonSecretPasskeyFields_StillCompileAndFilter()
        {
            PwEntry pwe = NewEntryWithSecret(PrfSecretName);
            Assert.AreEqual("passkey-user", SecretFieldGuard.SafeCompile(pwe, "{S:KPEX_PASSKEY_USERNAME}", NewDatabase()));
            Assert.AreEqual("passkey-user", SecretFieldGuard.FilterRawValue(pwe, "passkey-user"));
            Assert.AreEqual("KPEX_PASSKEY_USERNAME", SecretFieldGuard.FilterRawValue(pwe, "KPEX_PASSKEY_USERNAME"));
        }

        // ---- SafeCompile: placeholders that name the key ----

        [TestCase("{S:KPEX_PASSKEY_PRIVATE_KEY_PEM}")]
        [TestCase("{s:kpex_passkey_private_key_pem}")]
        [TestCase("{T-CONV:/{S:KPEX_PASSKEY_PRIVATE_KEY_PEM}/Base64/}")]
        [TestCase("{T-CONV:/{S:KPEX_PASSKEY_PRIVATE_KEY_PEM}/Hex/}")]
        [TestCase("{T-CONV:/{S:KPEX_PASSKEY_PRIVATE_KEY_PEM}/Upper/}")]
        [TestCase("{T-REPLACE-RX:/{S:KPEX_PASSKEY_PRIVATE_KEY_PEM}/-----[^-]+-----//}")]
        public void F03_SafeCompile_PlaceholderNamingKey_ReturnsEmpty(string template)
        {
            PwEntry pwe = NewEntryWithKey("Site");
            Assert.AreEqual("", SecretFieldGuard.SafeCompile(pwe, template, NewDatabase()));
        }

        [Test]
        public void F03_SafeCompile_AliasOfKey_ReturnsEmpty()
        {
            // The template does not name the key field, but the alias does. The copy compiled
            // against has no key strings, so the alias resolves to nothing.
            PwEntry pwe = NewEntryWithKey("Site");
            pwe.Strings.Set("Alias", new ProtectedString(false, "{S:KPEX_PASSKEY_PRIVATE_KEY_PEM}"));
            Assert.AreEqual("", SecretFieldGuard.SafeCompile(pwe, "{S:Alias}", NewDatabase()));

            // A transform of the alias cannot reveal the key either, because the key is not in the copy
            string transformed = SecretFieldGuard.SafeCompile(pwe, "{T-CONV:/{S:Alias}/Base64/}", NewDatabase());
            Assert.IsFalse(transformed.Contains(KeyBody.Substring(0, 40)));
        }

        [Test]
        public void F03_SafeCompile_NullOrEmptyTemplate_ReturnedUnchanged()
        {
            PwEntry pwe = NewEntryWithKey("Site");
            Assert.IsNull(SecretFieldGuard.SafeCompile(pwe, null, NewDatabase()));
            Assert.AreEqual("", SecretFieldGuard.SafeCompile(pwe, "", NewDatabase()));
        }

        // ---- SafeCompile: output filter ----

        [Test]
        public void F03_SafeCompile_OutputContainingKeyFragment_ReturnsEmpty()
        {
            // 40 characters of the key body, crossing a line break in the PEM
            PwEntry pwe = NewEntryWithKey("Site");
            pwe.Strings.Set("Notes2", new ProtectedString(false, KeyBody.Substring(50, 40)));
            Assert.AreEqual("", SecretFieldGuard.SafeCompile(pwe, "{S:Notes2}", NewDatabase()));
        }

        [Test]
        public void F03_SafeCompile_OutputContainingPrivateKeyHeader_ReturnsEmpty()
        {
            PwEntry pwe = NewEntry("Site", "alice", "pw");
            pwe.Strings.Set("Notes2", new ProtectedString(false, "-----BEGIN PRIVATE KEY-----"));
            Assert.AreEqual("", SecretFieldGuard.SafeCompile(pwe, "{S:Notes2}", NewDatabase()));
        }

        [Test]
        public void F03_SafeCompile_OutputShortKeyFragment_IsNotBlockedByWindowCheck()
        {
            // Fragments under 40 characters are not treated as key material by the window check
            PwEntry pwe = NewEntryWithKey("Site");
            pwe.Strings.Set("Notes2", new ProtectedString(false, KeyBody.Substring(10, 20)));
            Assert.AreEqual(KeyBody.Substring(10, 20), SecretFieldGuard.SafeCompile(pwe, "{S:Notes2}", NewDatabase()));
        }

        [Test]
        public void F03_CrossEntryRef_ResidualRisk_IsDocumented()
        {
            // Another entry in the same database holds the key, and this entry's template refers
            // to its Password. The key is not reachable through the copy (it is only in the other
            // entry), so this relies on the output filter, which catches the PEM text.
            // A transform of the reference (for example Base64) would not be caught by the output
            // filter. That gap is a known residual risk and is not asserted here.
            PwDatabase db = NewDatabase();
            PwEntry holder = NewEntry("Holder", "alice", "pw");
            PwEntry other = NewEntry("Other", "bob", "{S:KPEX_PASSKEY_PRIVATE_KEY_PEM}");
            other.Strings.Set(KeyName, new ProtectedString(true, Pem));
            db.RootGroup.AddEntry(holder, true);
            db.RootGroup.AddEntry(other, true);

            string template = "{REF:P@I:" + Hex(other) + "}";

            Assert.AreEqual("", CompileWithRefs(holder, template, db));
        }

        [Test]
        public void SafeCompile_RefToOrdinaryEntry_Resolves()
        {
            // Shows that the REF path is really exercised by the tests above
            PwDatabase db = NewDatabase();
            PwEntry holder = NewEntry("Holder", "alice", "pw");
            PwEntry other = NewEntry("Other", "bob", "plain-password");
            db.RootGroup.AddEntry(holder, true);
            db.RootGroup.AddEntry(other, true);

            Assert.AreEqual("plain-password", CompileWithRefs(holder, "{REF:P@I:" + Hex(other) + "}", db));
        }

        // ---- SafeCompile: ordinary templates still work ----

        [Test]
        public void SafeCompile_OrdinaryTemplates_CompileOnEntryWithoutKey()
        {
            PwDatabase db = NewDatabase();
            PwEntry pwe = NewEntry("Site", "alice", "pw");
            pwe.Strings.Set("Other", new ProtectedString(false, "value"));
            Assert.AreEqual("alice", SecretFieldGuard.SafeCompile(pwe, "{USERNAME}", db));
            Assert.AreEqual("value", SecretFieldGuard.SafeCompile(pwe, "{S:Other}", db));
            Assert.AreEqual("ABC", SecretFieldGuard.SafeCompile(pwe, "{T-CONV:/abc/Upper/}", db));
            Assert.AreEqual("plain", SecretFieldGuard.SafeCompile(pwe, "plain", db));
        }

        [Test]
        public void SafeCompile_OrdinaryTemplates_CompileOnEntryWithKey()
        {
            PwDatabase db = NewDatabase();
            PwEntry pwe = NewEntryWithKey("Site");
            pwe.Strings.Set("Other", new ProtectedString(false, "value"));
            Assert.AreEqual("alice", SecretFieldGuard.SafeCompile(pwe, "{USERNAME}", db));
            Assert.AreEqual("value", SecretFieldGuard.SafeCompile(pwe, "{S:Other}", db));
            Assert.AreEqual("ABC", SecretFieldGuard.SafeCompile(pwe, "{T-CONV:/abc/Upper/}", db));
            Assert.AreEqual("cred-123", SecretFieldGuard.SafeCompile(pwe, "{S:KPEX_PASSKEY_CREDENTIAL_ID}", db));
        }

        // ---- FilterRawValue ----

        [Test]
        public void F03_FilterRawValue_BlocksPasskeyPlaceholderAndKeyText()
        {
            PwEntry pwe = NewEntry("Site", "alice", "pw");
            Assert.AreEqual("", SecretFieldGuard.FilterRawValue(pwe, "{S:KPEX_PASSKEY_PRIVATE_KEY_PEM}"));
            Assert.AreEqual("", SecretFieldGuard.FilterRawValue(pwe, "-----BEGIN PRIVATE KEY-----"));
            Assert.AreEqual("", SecretFieldGuard.FilterRawValue(pwe, "kpex_passkey_private_key_pem"));
        }

        [Test]
        public void F03_FilterRawValue_BlocksKeyFragmentWhenEntryHoldsKey()
        {
            PwEntry pwe = NewEntryWithKey("Site");
            Assert.AreEqual("", SecretFieldGuard.FilterRawValue(pwe, KeyBody.Substring(0, 50)));
        }

        [Test]
        public void F03_FilterRawValue_PassesOrdinaryValues()
        {
            PwEntry pwe = NewEntryWithKey("Site");
            Assert.AreEqual("{USERNAME}", SecretFieldGuard.FilterRawValue(pwe, "{USERNAME}"));
            Assert.AreEqual("KPEX_PASSKEY_CREDENTIAL_ID", SecretFieldGuard.FilterRawValue(pwe, "KPEX_PASSKEY_CREDENTIAL_ID"));
            Assert.AreEqual("", SecretFieldGuard.FilterRawValue(pwe, ""));
            Assert.IsNull(SecretFieldGuard.FilterRawValue(pwe, null));
        }

        // ---- Free-text search (F22) ----

        private static PwObjectList<PwEntry> Search(PwGroup root, string text)
        {
            SearchParameters sp = new SearchParameters();
            sp.ComparisonMode = StringComparison.InvariantCultureIgnoreCase;
            sp.SearchString = text;
            sp.SearchInUserNames = true;
            sp.SearchInTitles = true;
            sp.SearchInTags = true;
            sp.SearchInOther = true;

            PwObjectList<PwEntry> output = new PwObjectList<PwEntry>();
            root.SearchEntries(sp, output);
            return output;
        }

        [Test]
        public void F22_SearchMatchingOnlyKeyText_IsRemoved()
        {
            PwDatabase db = NewDatabase();
            PwEntry keyOnly = NewEntryWithKey("Bank");
            db.RootGroup.AddEntry(keyOnly, true);

            // Without the guard, the search finds the entry through the private key text
            Assert.AreEqual(1, Search(db.RootGroup, "MIGHAgEAMBMG").UCount);

            PwObjectList<PwEntry> results = Search(db.RootGroup, "MIGHAgEAMBMG");
            SecretFieldGuard.RemovePasskeyOnlyMatches(new SearchParameters
            {
                ComparisonMode = StringComparison.InvariantCultureIgnoreCase,
                SearchString = "MIGHAgEAMBMG",
                SearchInUserNames = true,
                SearchInTitles = true,
                SearchInTags = true,
                SearchInOther = true
            }, results);
            Assert.AreEqual(0, results.UCount);
        }

        [Test]
        public void F22_SearchMatchingTitle_StaysWhenEntryHasKey()
        {
            PwDatabase db = NewDatabase();
            PwEntry bank = NewEntryWithKey("Bank");
            db.RootGroup.AddEntry(bank, true);

            PwObjectList<PwEntry> results = Search(db.RootGroup, "Bank");
            SearchParameters sp = new SearchParameters
            {
                ComparisonMode = StringComparison.InvariantCultureIgnoreCase,
                SearchString = "Bank",
                SearchInTitles = true,
                SearchInOther = true
            };
            SecretFieldGuard.RemovePasskeyOnlyMatches(sp, results);
            Assert.AreEqual(1, results.UCount);
        }

        [Test]
        public void F22_SearchOnEntryWithoutKeyStrings_IsUntouched()
        {
            PwDatabase db = NewDatabase();
            PwEntry plain = NewEntry("Bank", "alice", "pw");
            plain.Strings.Set("Notes2", new ProtectedString(false, "needle-text"));
            db.RootGroup.AddEntry(plain, true);

            PwObjectList<PwEntry> results = Search(db.RootGroup, "needle-text");
            Assert.AreEqual(1, results.UCount);
            SearchParameters sp = new SearchParameters
            {
                ComparisonMode = StringComparison.InvariantCultureIgnoreCase,
                SearchString = "needle-text",
                SearchInOther = true
            };
            SecretFieldGuard.RemovePasskeyOnlyMatches(sp, results);
            Assert.AreEqual(1, results.UCount);
        }

        [Test]
        public void F22_RemovePasskeyOnlyMatches_NullArgumentsAreIgnored()
        {
            SecretFieldGuard.RemovePasskeyOnlyMatches(null, new PwObjectList<PwEntry>());
            SecretFieldGuard.RemovePasskeyOnlyMatches(new SearchParameters(), null);
        }
    }
}
