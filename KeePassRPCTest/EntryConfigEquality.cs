using KeePassLib;
using KeePassRPC;
using KeePassRPC.Models;
using KeePassRPC.Models.Persistent;
using KeePassRPC.Models.Shared;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class EntryConfigEquality
    {
        private const string UuidA = "AAAAAAAAAAAAAAAAAAAAAA==";
        private const string UuidB = "AQAAAAAAAAAAAAAAAAAAAA==";
        private const string UuidC = "AgAAAAAAAAAAAAAAAAAAAA==";
        private const string UuidD = "AwAAAAAAAAAAAAAAAAAAAA==";

        // Builds a V2 JSON config. Only the parameters vary between the tests below.
        private static string BuildJson(string passwordUuid, string usernameUuid, string passwordId, string altUrlsJson)
        {
            return "{\"version\":2,\"altUrls\":" + altUrlsJson +
                ",\"authenticationMethods\":[\"password\"],\"matcherConfigs\":[{\"matcherType\":\"Url\"}]," +
                "\"fields\":[" +
                "{\"uuid\":\"" + passwordUuid + "\",\"valuePath\":\"Password\",\"page\":1,\"type\":\"Password\"," +
                "\"matcherConfigs\":[{\"customMatcher\":{\"ids\":[\"" + passwordId + "\"],\"names\":[\"password\"]," +
                "\"types\":[\"password\"],\"queries\":[],\"labels\":[\"Pass\"],\"autocompleteValues\":[\"current-password\"]}}]}," +
                "{\"uuid\":\"" + usernameUuid + "\",\"valuePath\":\"UserName\",\"page\":1,\"type\":\"Text\"," +
                "\"matcherConfigs\":[{\"customMatcher\":{\"ids\":[\"username\"],\"names\":[\"username\"],\"types\":[\"text\"],\"queries\":[]}}]}" +
                "]}";
        }

        private static EntryConfigv2 Deserialise(string json)
        {
            var pwe = new PwEntry(true, true);
            pwe.CustomData.Set("KPRPC JSON", json);
            return pwe.GetKPRPCConfigV2(MatchAccuracyMethod.Domain);
        }

        [Test]
        public void IndependentlyDeserialisedCopiesAreEqualWithSameHashCodes()
        {
            string json = BuildJson(UuidA, UuidB, "password", "[\"http://test.com\"]");
            var first = Deserialise(json);
            var second = Deserialise(json);

            Assert.AreNotSame(first, second);
            Assert.IsNotNull(first.Fields[0].MatcherConfigs[0].CustomMatcher.Labels);
            Assert.IsNotNull(first.Fields[0].MatcherConfigs[0].CustomMatcher.AutocompleteValues);

            // Arrays, matchers, fields and the whole config
            Assert.IsTrue(first.Equals(second));
            Assert.AreEqual(first.GetHashCode(), second.GetHashCode());

            Assert.IsTrue(first.MatcherConfigs[0].Equals(second.MatcherConfigs[0]));
            Assert.AreEqual(first.MatcherConfigs[0].GetHashCode(), second.MatcherConfigs[0].GetHashCode());

            var firstMatcher = first.Fields[0].MatcherConfigs[0].CustomMatcher;
            var secondMatcher = second.Fields[0].MatcherConfigs[0].CustomMatcher;
            Assert.IsTrue(firstMatcher.Equals(secondMatcher));
            Assert.AreEqual(firstMatcher.GetHashCode(), secondMatcher.GetHashCode());

            Assert.IsTrue(first.Fields[0].Equals(second.Fields[0]));
            Assert.AreEqual(first.Fields[0].GetHashCode(), second.Fields[0].GetHashCode());
            Assert.IsTrue(first.Fields[1].Equals(second.Fields[1]));
            Assert.AreEqual(first.Fields[1].GetHashCode(), second.Fields[1].GetHashCode());
        }

        [Test]
        public void ConfigsDifferingOnlyInDefaultFieldUuidsAreSimilarEnoughButNotEqual()
        {
            var first = Deserialise(BuildJson(UuidA, UuidB, "password", "[]"));
            var second = Deserialise(BuildJson(UuidC, UuidD, "password", "[]"));

            Assert.IsFalse(first.Equals(second));
            Assert.IsTrue(first.SimilarEnoughToNotJustifySaving(second));
        }

        [Test]
        public void FreshDefaultConfigsHaveDifferentUuidsButAreSimilarEnough()
        {
            var first = new EntryConfigv1(MatchAccuracyMethod.Domain).ConvertToV2(new GuidService());
            var second = new EntryConfigv1(MatchAccuracyMethod.Domain).ConvertToV2(new GuidService());

            Assert.AreNotEqual(first.Fields[0].Uuid, second.Fields[0].Uuid);
            Assert.IsTrue(first.SimilarEnoughToNotJustifySaving(second));
        }

        [Test]
        public void GenuineDifferencesAreNotSimilarEnough()
        {
            var baseline = Deserialise(BuildJson(UuidA, UuidB, "password", "[]"));
            var extraAltUrl = Deserialise(BuildJson(UuidA, UuidB, "password", "[\"http://test.com\"]"));
            var differentMatcherId = Deserialise(BuildJson(UuidA, UuidB, "pass", "[]"));

            Assert.IsFalse(baseline.SimilarEnoughToNotJustifySaving(extraAltUrl));
            Assert.IsFalse(baseline.SimilarEnoughToNotJustifySaving(differentMatcherId));
            Assert.IsFalse(baseline.SimilarEnoughToNotJustifySaving(null));
        }

        [Test]
        public void NullAndEmptyArraysAreSimilarEnoughButNotEqual()
        {
            var withNulls = new EntryConfigv2
            {
                AltUrls = null,
                AuthenticationMethods = null,
                MatcherConfigs = null,
                Fields = null
            };
            var withEmpties = new EntryConfigv2
            {
                AltUrls = new string[0],
                AuthenticationMethods = new string[0],
                MatcherConfigs = new EntryMatcherConfig[0],
                Fields = new Field[0]
            };

            Assert.IsTrue(withNulls.SimilarEnoughToNotJustifySaving(withEmpties));
            Assert.IsTrue(withEmpties.SimilarEnoughToNotJustifySaving(withNulls));
            Assert.IsFalse(withNulls.Equals(withEmpties));
        }

        [Test]
        public void NullAndEmptyNestedMatcherArraysAreSimilarEnough()
        {
            var fieldWithNull = new Field
            {
                Uuid = UuidA,
                Name = "password",
                MatcherConfigs = new[] { new FieldMatcherConfig { CustomMatcher = new FieldMatcher { Ids = null } } }
            };
            var fieldWithEmpty = new Field
            {
                Uuid = UuidB,
                Name = "password",
                MatcherConfigs = new[] { new FieldMatcherConfig { CustomMatcher = new FieldMatcher { Ids = new string[0] } } }
            };

            Assert.IsTrue(fieldWithNull.EqualsIgnoringUuid(fieldWithEmpty));
            Assert.IsFalse(fieldWithNull.Equals(fieldWithEmpty));

            var withNull = new EntryConfigv2 { Fields = new[] { fieldWithNull } };
            var withEmpty = new EntryConfigv2 { Fields = new[] { fieldWithEmpty } };
            Assert.IsTrue(withNull.SimilarEnoughToNotJustifySaving(withEmpty));
        }

        [Test]
        public void NullUuidDoesNotThrow()
        {
            var a = new Field { Uuid = null, Name = "x" };
            var b = new Field { Uuid = null, Name = "x" };
            var c = new Field { Uuid = UuidA, Name = "x" };

            Assert.IsTrue(a.Equals(b));
            Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
            Assert.IsFalse(a.Equals(c));
            Assert.IsTrue(a.EqualsIgnoringUuid(c));

            var resolved = new ResolvedField { Uuid = null, ResolvedValue = "v" };
            Assert.IsFalse(resolved.Equals(new ResolvedField { Uuid = UuidA, ResolvedValue = "v" }));
            Assert.AreEqual(resolved.GetHashCode(), new ResolvedField { Uuid = null, ResolvedValue = "v" }.GetHashCode());
        }
    }
}
