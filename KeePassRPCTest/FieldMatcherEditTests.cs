using System;
using System.Collections.Generic;
using System.Reflection;
using KeePassRPC.Models.Shared;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class FieldMatcherEditTests
    {
        // A field with a rich primary custom matcher followed by a heuristic config.
        private static FieldMatcherConfig[] RichConfigs()
        {
            return new[]
            {
                new FieldMatcherConfig
                {
                    MatcherType = FieldMatcherType.Custom,
                    Weight = 7,
                    ActionOnMatch = MatchAction.WeightedMatch,
                    CustomMatcher = new FieldMatcher
                    {
                        MatchLogic = MatcherLogic.All,
                        Ids = new[] { "id1", "id2" },
                        Names = new[] { "n1", "n2" },
                        Types = new[] { "text" },
                        Queries = new[] { "#q" },
                        Labels = new[] { "Label one", "Label two" },
                        AutocompleteValues = new[] { "username" },
                        MinLength = 2,
                        MaxLength = 50
                    }
                },
                new FieldMatcherConfig
                {
                    MatcherType = FieldMatcherType.UsernameDefaultHeuristic,
                    Weight = 3
                }
            };
        }

        private static bool SameConfigs(FieldMatcherConfig[] a, FieldMatcherConfig[] b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == null || b[i] == null)
                {
                    if (a[i] != null || b[i] != null) return false;
                }
                else if (!a[i].Equals(b[i]))
                {
                    return false;
                }
            }
            return true;
        }

        [Test]
        public void OkWithoutChangesReturnsSameInstanceAndStructurallyEqualConfigs()
        {
            FieldMatcherConfig[] existing = RichConfigs();
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "id1", "n1", "text", "#q");

            Assert.AreSame(existing, result);
            Assert.IsTrue(SameConfigs(existing, RichConfigs()));
        }

        [Test]
        public void EditingIdKeepsLabelsAutocompleteExtrasAndOtherMembers()
        {
            FieldMatcherConfig[] existing = RichConfigs();
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "newId", "n1", "text", "#q");

            Assert.AreNotSame(existing, result);
            Assert.AreEqual(2, result.Length);
            Assert.AreSame(existing[1], result[1], "second config should be untouched");

            FieldMatcherConfig primary = result[0];
            FieldMatcher m = primary.CustomMatcher;
            CollectionAssert.AreEqual(new[] { "newId", "id2" }, m.Ids);
            CollectionAssert.AreEqual(new[] { "n1", "n2" }, m.Names);
            CollectionAssert.AreEqual(new[] { "text" }, m.Types);
            CollectionAssert.AreEqual(new[] { "#q" }, m.Queries);
            CollectionAssert.AreEqual(new[] { "Label one", "Label two" }, m.Labels);
            CollectionAssert.AreEqual(new[] { "username" }, m.AutocompleteValues);
            Assert.AreEqual(MatcherLogic.All, m.MatchLogic);
            Assert.AreEqual(2, m.MinLength);
            Assert.AreEqual(50, m.MaxLength);
            Assert.AreEqual(7, primary.Weight);
            Assert.AreEqual(MatchAction.WeightedMatch, primary.ActionOnMatch);
            Assert.AreEqual(FieldMatcherType.Custom, primary.MatcherType);
        }

        [Test]
        public void ClearingIdRemovesOnlyFirstId()
        {
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(RichConfigs(), "", "n1", "text", "#q");

            CollectionAssert.AreEqual(new[] { "id2" }, result[0].CustomMatcher.Ids);
            CollectionAssert.AreEqual(new[] { "Label one", "Label two" }, result[0].CustomMatcher.Labels);
        }

        [Test]
        public void ClearingOnlyValueGivesEmptyArray()
        {
            FieldMatcherConfig[] existing = new[]
            {
                new FieldMatcherConfig { CustomMatcher = new FieldMatcher { Names = new[] { "only" } } }
            };
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "", "", "", "");

            Assert.IsNotNull(result[0].CustomMatcher.Names);
            Assert.IsEmpty(result[0].CustomMatcher.Names);
        }

        [Test]
        public void HeuristicOnlyWithNewIdPutsCustomConfigFirst()
        {
            FieldMatcherConfig heuristic = new FieldMatcherConfig { MatcherType = FieldMatcherType.PasswordDefaultHeuristic, Weight = 3 };
            FieldMatcherConfig[] existing = new[] { heuristic };
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "newId", "", "", "");

            Assert.AreEqual(2, result.Length);
            Assert.IsNull(result[0].MatcherType, "new config should be a custom matcher");
            CollectionAssert.AreEqual(new[] { "newId" }, result[0].CustomMatcher.Ids);
            Assert.AreSame(heuristic, result[1]);
            Assert.AreEqual(FieldMatcherType.PasswordDefaultHeuristic, result[1].MatcherType);
        }

        [Test]
        public void HeuristicOnlyWithNoValuesReturnsSameInstance()
        {
            FieldMatcherConfig[] existing = new[] { new FieldMatcherConfig { MatcherType = FieldMatcherType.UsernameDefaultHeuristic } };
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "  ", null, "", null);

            Assert.AreSame(existing, result);
        }

        [Test]
        public void PrimaryCustomIsFoundWhenNotFirst()
        {
            FieldMatcherConfig heuristic = new FieldMatcherConfig { MatcherType = FieldMatcherType.UsernameDefaultHeuristic };
            FieldMatcherConfig[] existing = new[]
            {
                heuristic,
                new FieldMatcherConfig { MatcherType = FieldMatcherType.Custom, CustomMatcher = new FieldMatcher { Ids = new[] { "old" } } }
            };
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "new", "", "", "");

            Assert.AreEqual(2, result.Length);
            Assert.AreSame(heuristic, result[0]);
            CollectionAssert.AreEqual(new[] { "new" }, result[1].CustomMatcher.Ids);
            Assert.AreEqual(FieldMatcherType.Custom, result[1].MatcherType);
        }

        [Test]
        public void FindPrimaryCustomSkipsHeuristicsAndNulls()
        {
            FieldMatcherConfig custom = new FieldMatcherConfig { CustomMatcher = new FieldMatcher { Ids = new[] { "x" } } };
            FieldMatcherConfig[] configs = new[]
            {
                null,
                new FieldMatcherConfig { MatcherType = FieldMatcherType.PasswordDefaultHeuristic },
                custom
            };

            Assert.AreSame(custom, FieldMatcherConfig.FindPrimaryCustom(configs));
            Assert.IsNull(FieldMatcherConfig.FindPrimaryCustom(null));
            Assert.IsNull(FieldMatcherConfig.FindPrimaryCustom(new FieldMatcherConfig[0]));
        }

        [Test]
        public void GetPrimaryValuesReadsFirstValuesAndReturnsEmptyWhenMissing()
        {
            string id, name, htmlType, query;
            FieldMatcherConfig.GetPrimaryValues(RichConfigs(), out id, out name, out htmlType, out query);
            Assert.AreEqual("id1", id);
            Assert.AreEqual("n1", name);
            Assert.AreEqual("text", htmlType);
            Assert.AreEqual("#q", query);

            FieldMatcherConfig.GetPrimaryValues(null, out id, out name, out htmlType, out query);
            Assert.AreEqual("", id);
            Assert.AreEqual("", name);
            Assert.AreEqual("", htmlType);
            Assert.AreEqual("", query);
        }

        [Test]
        public void NullMatcherConfigsWithValueCreatesCustomConfig()
        {
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(null, "id", "name", "text", "#q");

            Assert.AreEqual(1, result.Length);
            FieldMatcher m = result[0].CustomMatcher;
            CollectionAssert.AreEqual(new[] { "id" }, m.Ids);
            CollectionAssert.AreEqual(new[] { "name" }, m.Names);
            CollectionAssert.AreEqual(new[] { "text" }, m.Types);
            CollectionAssert.AreEqual(new[] { "#q" }, m.Queries);
        }

        [Test]
        public void NullMatcherConfigsWithNoValuesReturnsNull()
        {
            Assert.IsNull(FieldMatcherConfig.ApplyPrimaryEdit(null, "", null, " ", ""));
        }

        [Test]
        public void NullArraysInsideMatcherStayNullUntilEdited()
        {
            FieldMatcherConfig[] existing = new[]
            {
                new FieldMatcherConfig
                {
                    CustomMatcher = new FieldMatcher { Labels = new[] { "L" } }
                }
            };

            Assert.AreSame(existing, FieldMatcherConfig.ApplyPrimaryEdit(existing, "", "", "", ""));

            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "x", "", "", "");
            CollectionAssert.AreEqual(new[] { "x" }, result[0].CustomMatcher.Ids);
            Assert.IsNull(result[0].CustomMatcher.Names);
            Assert.IsNull(result[0].CustomMatcher.Types);
            Assert.IsNull(result[0].CustomMatcher.Queries);
            CollectionAssert.AreEqual(new[] { "L" }, result[0].CustomMatcher.Labels);

            result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "", "", "text", "");
            CollectionAssert.AreEqual(new[] { "text" }, result[0].CustomMatcher.Types);
            Assert.IsNull(result[0].CustomMatcher.Ids);
        }

        [Test]
        public void PrimaryConfigWithoutCustomMatcherGetsOne()
        {
            FieldMatcherConfig[] existing = new[] { new FieldMatcherConfig { MatcherType = FieldMatcherType.Custom, Weight = 4 } };
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "id", "", "", "");

            CollectionAssert.AreEqual(new[] { "id" }, result[0].CustomMatcher.Ids);
            Assert.AreEqual(4, result[0].Weight);
            Assert.IsNull(existing[0].CustomMatcher);
        }

        [Test]
        public void WhitespaceOnlyChangeIsUnchanged()
        {
            FieldMatcherConfig[] existing = RichConfigs();
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "  id1\t", " n1 ", "text ", " #q");

            Assert.AreSame(existing, result);
        }

        [Test]
        public void EditedValuesAreTrimmedBeforeStoring()
        {
            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(RichConfigs(), "  newId  ", "", "", "");

            CollectionAssert.AreEqual(new[] { "newId", "id2" }, result[0].CustomMatcher.Ids);
        }

        [Test]
        public void InputArrayAndObjectsAreNotMutated()
        {
            FieldMatcherConfig[] existing = RichConfigs();
            FieldMatcherConfig[] expected = RichConfigs();

            FieldMatcherConfig[] result = FieldMatcherConfig.ApplyPrimaryEdit(existing, "changed", "changed", "changed", "changed");

            Assert.AreNotSame(existing, result);
            Assert.IsTrue(SameConfigs(existing, expected));
            Assert.AreNotSame(existing[0], result[0]);
            Assert.AreNotSame(existing[0].CustomMatcher.Ids, result[0].CustomMatcher.Ids);
            CollectionAssert.AreEqual(new[] { "changed", "id2" }, result[0].CustomMatcher.Ids);
            Assert.AreEqual("changed", result[0].CustomMatcher.Names[0]);
            Assert.AreEqual("changed", result[0].CustomMatcher.Types[0]);
            Assert.AreEqual("changed", result[0].CustomMatcher.Queries[0]);
        }

        [Test]
        public void CloneIsStructurallyEqualAndDoesNotShareArrays()
        {
            FieldMatcherConfig original = RichConfigs()[0];
            FieldMatcherConfig clone = original.Clone();

            Assert.IsTrue(original.Equals(clone));
            Assert.AreNotSame(original, clone);
            Assert.AreNotSame(original.CustomMatcher, clone.CustomMatcher);
            Assert.AreNotSame(original.CustomMatcher.Ids, clone.CustomMatcher.Ids);
            Assert.AreNotSame(original.CustomMatcher.Labels, clone.CustomMatcher.Labels);
        }

        [Test]
        public void CloneOfConfigWithoutMatcherKeepsNullMatcher()
        {
            FieldMatcherConfig clone = new FieldMatcherConfig { MatcherType = FieldMatcherType.UsernameDefaultHeuristic }.Clone();

            Assert.IsNull(clone.CustomMatcher);
            Assert.AreEqual(FieldMatcherType.UsernameDefaultHeuristic, clone.MatcherType);
        }

        [Test]
        public void CloneCopiesEveryPublicMemberOfFieldMatcherConfig()
        {
            FieldMatcherConfig original = new FieldMatcherConfig();
            FillMembers(original, "FieldMatcherConfig");

            FieldMatcherConfig clone = original.Clone();

            AssertMembersEqual(original, clone, "FieldMatcherConfig");
        }

        [Test]
        public void CloneCopiesEveryPublicMemberOfFieldMatcher()
        {
            FieldMatcher original = new FieldMatcher();
            FillMembers(original, "FieldMatcher");

            FieldMatcher clone = original.Clone();

            AssertMembersEqual(original, clone, "FieldMatcher");
        }

        // Reflection helpers for the clone coverage tests. A member that is added to either class without a
        // matching line in Clone() will be null/default in the clone and fail the comparison.

        private static List<MemberInfo> PublicMembers(Type type)
        {
            var members = new List<MemberInfo>();
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
                members.Add(field);
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.CanRead && property.CanWrite)
                    members.Add(property);
            }
            Assert.IsNotEmpty(members, "no public members found on " + type);
            return members;
        }

        private static Type MemberType(MemberInfo member)
        {
            FieldInfo field = member as FieldInfo;
            return field != null ? field.FieldType : ((PropertyInfo)member).PropertyType;
        }

        private static object GetMember(MemberInfo member, object target)
        {
            FieldInfo field = member as FieldInfo;
            return field != null ? field.GetValue(target) : ((PropertyInfo)member).GetValue(target, null);
        }

        private static void SetMember(MemberInfo member, object target, object value)
        {
            FieldInfo field = member as FieldInfo;
            if (field != null)
                field.SetValue(target, value);
            else
                ((PropertyInfo)member).SetValue(target, value, null);
        }

        private static void FillMembers(object target, string path)
        {
            foreach (MemberInfo member in PublicMembers(target.GetType()))
            {
                string memberPath = path + "." + member.Name;
                SetMember(member, target, CreateValue(MemberType(member), memberPath));
            }
        }

        private static object CreateValue(Type type, string path)
        {
            if (type == typeof(string))
                return "v-" + path;
            if (type == typeof(string[]))
                return new[] { "a-" + path, "b-" + path };
            if (type == typeof(int?))
                return 42;
            if (type == typeof(FieldMatcher))
            {
                FieldMatcher matcher = new FieldMatcher();
                FillMembers(matcher, path);
                return matcher;
            }

            Type enumType = Nullable.GetUnderlyingType(type) ?? type;
            if (enumType.IsEnum)
            {
                // Last declared value is never the default (0) for these enums
                Array values = Enum.GetValues(enumType);
                return values.GetValue(values.Length - 1);
            }

            throw new NotSupportedException("FieldMatcherEditTests cannot fill " + type + " for " + path + "; extend CreateValue.");
        }

        private static void AssertMembersEqual(object expected, object actual, string path)
        {
            Assert.IsNotNull(actual, path + " clone is null");
            foreach (MemberInfo member in PublicMembers(expected.GetType()))
            {
                string memberPath = path + "." + member.Name;
                object expectedValue = GetMember(member, expected);
                object actualValue = GetMember(member, actual);

                Assert.IsNotNull(expectedValue, memberPath + " was not filled by the test");

                string[] expectedArray = expectedValue as string[];
                if (expectedArray != null)
                {
                    CollectionAssert.AreEqual(expectedArray, actualValue as string[], memberPath);
                    Assert.AreNotSame(expectedArray, actualValue, memberPath + " array is shared with the original");
                }
                else if (expectedValue is FieldMatcher || expectedValue is FieldMatcherConfig)
                {
                    Assert.AreNotSame(expectedValue, actualValue, memberPath + " object is shared with the original");
                    AssertMembersEqual(expectedValue, actualValue, memberPath);
                }
                else
                {
                    Assert.AreEqual(expectedValue, actualValue, memberPath);
                }
            }
        }
    }
}
