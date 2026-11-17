using System;
using System.Reflection;
using Jayrock.JsonRpc;
using KeePassRPC;
using KeePassRPC.JsonRpc;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    /// <summary>
    /// Tests for the generator methods used by clients that see KPRPC_FEATURE_DTO_V2_R2: the WithoutBackup variants
    /// and BackupGeneratedPassword. These run without a KeePass host. The service is built with null arguments, so
    /// each test only covers a path that returns or throws before any host member is used.
    /// </summary>
    [TestFixture]
    public class GenerateWithoutBackupTests
    {
        private static KeePassRPCService NewServiceWithoutHost()
        {
            return new KeePassRPCService(null, null, null);
        }

        private static CustomPasswordProfileDto InvalidProfile()
        {
            return new CustomPasswordProfileDto
            {
                Length = 30,
                AllowedChars = "O0Il1|",
                RequiredCharSets = null,
                ExcludeLookAlike = true
            };
        }

        [Test]
        public void GeneratePasswordFromProfileWithoutBackupRejectsInvalidProfileBeforeGenerating()
        {
            KeePassRPCService service = NewServiceWithoutHost();
            Assert.Throws<ArgumentException>(() => service.GeneratePasswordFromProfileWithoutBackup(InvalidProfile()));
        }

        [Test]
        public void BackupGeneratedPasswordIgnoresNullPassword()
        {
            KeePassRPCService service = NewServiceWithoutHost();
            Assert.DoesNotThrow(() => service.BackupGeneratedPassword(null, "https://example.com/"));
        }

        [Test]
        public void BackupGeneratedPasswordIgnoresEmptyPassword()
        {
            KeePassRPCService service = NewServiceWithoutHost();
            Assert.DoesNotThrow(() => service.BackupGeneratedPassword("", "https://example.com/"));
        }

        [Test]
        public void BackupGeneratedPasswordWithNullPasswordIsCallableOverJsonRpc()
        {
            // Goes through the same dispatcher a client request uses, so the method must be exposed as JSON-RPC.
            var dispatcher = new KprpcJsonRpcDispatcher(NewServiceWithoutHost());
            dispatcher.ClientMetadata = new ClientMetadata();
            string response = dispatcher.Process(
                "{\"id\":1,\"method\":\"BackupGeneratedPassword\",\"params\":[null,\"https://example.com/\"]}", true);

            Assert.IsNotNull(response);
            Assert.IsTrue(response.Contains("\"result\":null"), "Unexpected response: " + response);
        }

        [Test]
        public void NewGeneratorMethodsAreJsonRpcMethods()
        {
            AssertJsonRpcMethod("GeneratePasswordWithoutBackup", typeof(string), typeof(string));
            AssertJsonRpcMethod("GeneratePasswordFromProfileWithoutBackup", typeof(string), typeof(CustomPasswordProfileDto));
            AssertJsonRpcMethod("BackupGeneratedPassword", typeof(void), typeof(string), typeof(string));
        }

        [Test]
        public void ExistingGeneratorMethodsKeepTheirSignatures()
        {
            MethodInfo generate = typeof(KeePassRPCService).GetMethod("GeneratePassword",
                new[] { typeof(string), typeof(string) });
            Assert.IsNotNull(generate, "GeneratePassword(string, string) not found");
            Assert.AreEqual(typeof(string), generate.ReturnType);
            AssertHasJsonRpcMethodAttribute(generate);

            MethodInfo fromProfile = typeof(KeePassRPCService).GetMethod("GeneratePasswordFromProfile",
                new[] { typeof(CustomPasswordProfileDto), typeof(string) });
            Assert.IsNotNull(fromProfile, "GeneratePasswordFromProfile(CustomPasswordProfileDto, string) not found");
            Assert.AreEqual(typeof(string), fromProfile.ReturnType);
            AssertHasJsonRpcMethodAttribute(fromProfile);
        }

        private static void AssertJsonRpcMethod(string name, Type returnType, params Type[] parameterTypes)
        {
            MethodInfo m = typeof(KeePassRPCService).GetMethod(name, parameterTypes);
            Assert.IsNotNull(m, name + " not found with the expected parameters");
            Assert.AreEqual(returnType, m.ReturnType, name + " return type");
            AssertHasJsonRpcMethodAttribute(m);
        }

        private static void AssertHasJsonRpcMethodAttribute(MethodInfo m)
        {
            Assert.AreEqual(1, m.GetCustomAttributes(typeof(JsonRpcMethodAttribute), false).Length,
                m.Name + " must carry [JsonRpcMethod]");
        }
    }
}
