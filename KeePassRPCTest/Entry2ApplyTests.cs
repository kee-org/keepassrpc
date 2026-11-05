using System;
using KeePassRPC;
using KeePassRPC.Models;
using KeePassRPC.Models.DataExchange.V2;
using KeePassRPC.Models.Persistent;
using KeePassRPC.Models.Shared;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class Entry2ApplyTests
    {
        private const string EmptyGuidUuid = "AAAAAAAAAAAAAAAAAAAAAA==";
        private const string SuppliedUuid = "AQAAAAAAAAAAAAAAAAAAAA==";

        // Same starting point the service uses: the default config built from v1 defaults.
        private static EntryConfigv2 DefaultConf()
        {
            return new EntryConfigv1(MatchAccuracyMethod.Hostname)
                .ConvertToV2(new EntryConfigConvert.MockGuidService());
        }

        private static ResolvedField MakeField(string uuid, PlaceholderHandling? placeholderHandling,
            FieldMatcherConfig[] matcherConfigs)
        {
            return new ResolvedField
            {
                Uuid = uuid,
                Name = "user",
                ValuePath = "UserName",
                Page = 1,
                Type = FieldType.Text,
                PlaceholderHandling = placeholderHandling,
                MatcherConfigs = matcherConfigs
            };
        }

        private static FieldMatcherConfig CustomMatcher(string id)
        {
            return FieldMatcherConfig.ForSingleClientMatch(id, "name", FormFieldType.FFTusername);
        }

        [Test]
        public void BehaviourAndAuthenticationMethodsCopiedWhenPresent()
        {
            var conf = DefaultConf();
            var entry = new Entry2
            {
                Behaviour = EntryAutomationBehaviour.AlwaysAutoFillNeverAutoSubmit,
                AuthenticationMethods = new[] { "passkey", "password" },
                Fields = new ResolvedField[0]
            };

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, new EntryConfigConvert.MockGuidService());

            Assert.AreEqual(EntryAutomationBehaviour.AlwaysAutoFillNeverAutoSubmit, conf.Behaviour);
            CollectionAssert.AreEqual(new[] { "passkey", "password" }, conf.AuthenticationMethods);
        }

        [Test]
        public void BehaviourAndAuthenticationMethodsLeftAloneWhenAbsent()
        {
            var conf = DefaultConf();
            conf.Behaviour = EntryAutomationBehaviour.NeverAutoSubmit;
            conf.AuthenticationMethods = new[] { "facebook" };
            var entry = new Entry2
            {
                Behaviour = null,
                AuthenticationMethods = null,
                Fields = new ResolvedField[0]
            };

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, new EntryConfigConvert.MockGuidService());

            Assert.AreEqual(EntryAutomationBehaviour.NeverAutoSubmit, conf.Behaviour);
            CollectionAssert.AreEqual(new[] { "facebook" }, conf.AuthenticationMethods);
        }

        [TestCase(PlaceholderHandling.Enabled)]
        [TestCase(PlaceholderHandling.Disabled)]
        public void NonDefaultPlaceholderHandlingKept(PlaceholderHandling handling)
        {
            var conf = DefaultConf();
            var entry = new Entry2
            {
                Fields = new[] { MakeField(SuppliedUuid, handling, new[] { CustomMatcher("user") }) }
            };

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, new EntryConfigConvert.MockGuidService());

            Assert.AreEqual(1, conf.Fields.Length);
            Assert.AreEqual(handling, conf.Fields[0].PlaceholderHandling);
        }

        [Test]
        public void DefaultPlaceholderHandlingNormalisedToNull()
        {
            var conf = DefaultConf();
            var entry = new Entry2
            {
                Fields = new[] { MakeField(SuppliedUuid, PlaceholderHandling.Default, new[] { CustomMatcher("user") }) }
            };

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, new EntryConfigConvert.MockGuidService());

            Assert.IsFalse(conf.Fields[0].PlaceholderHandling.HasValue);
        }

        [Test]
        public void NullMatcherConfigsTolerated()
        {
            var conf = DefaultConf();
            var entry = new Entry2
            {
                Fields = new[] { MakeField(SuppliedUuid, null, null) }
            };

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, new EntryConfigConvert.MockGuidService());

            Assert.IsNotNull(conf.Fields[0].MatcherConfigs);
            Assert.AreEqual(0, conf.Fields[0].MatcherConfigs.Length);
        }

        [Test]
        public void NullElementsInMatcherConfigsFiltered()
        {
            var conf = DefaultConf();
            var custom = CustomMatcher("user");
            var entry = new Entry2
            {
                Fields = new[] { MakeField(SuppliedUuid, null, new[] { null, custom, null }) }
            };

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, new EntryConfigConvert.MockGuidService());

            Assert.AreEqual(1, conf.Fields[0].MatcherConfigs.Length);
            Assert.AreSame(custom, conf.Fields[0].MatcherConfigs[0]);
        }

        [TestCase(null)]
        [TestCase("")]
        public void MissingUuidGenerated(string uuid)
        {
            var conf = DefaultConf();
            var entry = new Entry2
            {
                Fields = new[] { MakeField(uuid, null, new[] { CustomMatcher("user") }) }
            };

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, new EntryConfigConvert.MockGuidService());

            // MockGuidService always returns Guid.Empty, so the generated value is its base64 form
            Assert.AreEqual(EmptyGuidUuid, conf.Fields[0].Uuid);
        }

        [Test]
        public void SuppliedUuidPreserved()
        {
            var conf = DefaultConf();
            var entry = new Entry2
            {
                Fields = new[] { MakeField(SuppliedUuid, null, new[] { CustomMatcher("user") }) }
            };

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, new EntryConfigConvert.MockGuidService());

            Assert.AreEqual(SuppliedUuid, conf.Fields[0].Uuid);
        }

        [Test]
        public void NullFieldsGiveEmptyFieldList()
        {
            var conf = DefaultConf();
            var entry = new Entry2 { Fields = null };

            Entry2ConfigMapper.ApplyEntry2ToConfig(conf, entry, new EntryConfigConvert.MockGuidService());

            Assert.IsNotNull(conf.Fields);
            Assert.AreEqual(0, conf.Fields.Length);
        }
    }
}
