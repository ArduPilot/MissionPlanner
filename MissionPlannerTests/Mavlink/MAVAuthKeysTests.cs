using System;
using System.IO;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MissionPlanner.Mavlink;
using MissionPlanner.Utilities;

namespace MissionPlannerTests.Mavlink
{
    [TestClass]
    public class MAVAuthKeysTests
    {
        private string directory;
        private string path;
        private readonly byte[] oldMac = { 1, 2, 3, 4, 5, 6 };
        private readonly byte[] newMac = { 6, 5, 4, 3, 2, 1 };

        [TestInitialize]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            path = Path.Combine(directory, "authkeys.xml");
        }

        [TestCleanup]
        public void CleanUp()
        {
            Directory.Delete(directory, true);
        }

        private AuthKeyStorage Storage(string id, params byte[][] addresses)
        {
            return new AuthKeyStorage(path, true, () => id, () => addresses);
        }

        private static MAVAuthKeys.AuthKeys SampleKeys()
        {
            return new MAVAuthKeys.AuthKeys
            {
                ["test"] = new MAVAuthKeys.AuthKey
                {
                    Name = "test",
                    Key = new byte[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
                        16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31 }
                }
            };
        }

        private void WriteLegacy(MAVAuthKeys.AuthKeys keys, byte[] mac)
        {
            using (var crypto = new Crypto(mac))
            using (var stream = File.Create(path))
            using (var encrypt = new CryptoStream(stream, crypto.algorithm.CreateEncryptor(), CryptoStreamMode.Write))
                new DataContractSerializer(typeof(MAVAuthKeys.AuthKeys),
                    new[] { typeof(MAVAuthKeys.AuthKey) }).WriteObject(encrypt, keys);
        }

        [TestMethod]
        public void WindowsKeysSurviveAdapterChanges()
        {
            var first = Storage("machine-id", oldMac);
            bool legacy;
            first.Load(out legacy);
            first.Save(SampleKeys());

            var second = Storage("machine-id", newMac);
            var keys = second.Load(out legacy);
            Assert.IsFalse(legacy);
            CollectionAssert.AreEqual(SampleKeys()["test"].Key, keys["test"].Key);
        }

        [TestMethod]
        public void LegacyKeysCanBeRecoveredAndMigrated()
        {
            WriteLegacy(SampleKeys(), oldMac);
            var storage = Storage("machine-id", newMac, oldMac);
            bool legacy;
            var keys = storage.Load(out legacy);
            Assert.IsTrue(legacy);
            storage.Save(keys);

            var migrated = Storage("machine-id", newMac);
            keys = migrated.Load(out legacy);
            Assert.IsFalse(legacy);
            CollectionAssert.AreEqual(SampleKeys()["test"].Key, keys["test"].Key);
        }

        [TestMethod]
        public void FailedLoadDoesNotOverwriteExistingFile()
        {
            WriteLegacy(SampleKeys(), oldMac);
            var original = File.ReadAllBytes(path);
            var storage = Storage("machine-id", newMac);
            Assert.ThrowsException<InvalidDataException>(() => { bool legacy; storage.Load(out legacy); });
            Assert.ThrowsException<InvalidOperationException>(() => storage.Save(SampleKeys()));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
        }

        [TestMethod]
        public void WrongMachineIdDoesNotOverwriteExistingFile()
        {
            var storage = Storage("machine-id", oldMac);
            bool legacy;
            storage.Load(out legacy);
            storage.Save(SampleKeys());
            var original = File.ReadAllBytes(storage.V1Path);

            var other = Storage("different-machine", newMac);
            Assert.ThrowsException<InvalidDataException>(() => other.Load(out legacy));
            Assert.ThrowsException<InvalidOperationException>(() => other.Save(SampleKeys()));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(storage.V1Path));
        }

        [TestMethod]
        public void NonWindowsKeepsLegacyFormat()
        {
            var storage = new AuthKeyStorage(path, false, () => null, () => new[] { oldMac });
            bool legacy;
            storage.Load(out legacy);
            storage.Save(SampleKeys());
            Assert.IsFalse(File.Exists(storage.V1Path));
            var keys = storage.Load(out legacy);
            Assert.IsTrue(legacy);
            CollectionAssert.AreEqual(SampleKeys()["test"].Key, keys["test"].Key);
        }

        [TestMethod]
        public void MissingMachineIdFallsBackToLegacyFormat()
        {
            WriteLegacy(SampleKeys(), oldMac);
            var storage = Storage(null, oldMac);
            bool legacy;
            var keys = storage.Load(out legacy);
            Assert.IsTrue(legacy);
            keys["second"] = new MAVAuthKeys.AuthKey { Name = "second", Key = new byte[32] };
            storage.Save(keys);
            Assert.IsFalse(File.Exists(storage.V1Path));

            keys = Storage(null, oldMac).Load(out legacy);
            Assert.IsTrue(legacy);
            Assert.IsTrue(keys.ContainsKey("second"));
        }

        [TestMethod]
        public void ThrowingMachineIdFallsBackToLegacyFormat()
        {
            var storage = new AuthKeyStorage(path, true, () => throw new UnauthorizedAccessException(), () => new[] { oldMac });
            bool legacy;
            storage.Load(out legacy);
            storage.Save(SampleKeys());
            Assert.IsTrue(File.Exists(path));
            Assert.IsFalse(File.Exists(storage.V1Path));
        }

        [TestMethod]
        public void MigrationLeavesLegacyFileForDowngrade()
        {
            WriteLegacy(SampleKeys(), oldMac);
            var original = File.ReadAllBytes(path);
            var storage = Storage("machine-id", oldMac);
            bool legacy;
            var keys = storage.Load(out legacy);
            storage.Save(keys);

            Assert.IsTrue(File.Exists(storage.V1Path));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
        }

        [TestMethod]
        public void EmptyFileIsTreatedAsNoKeys()
        {
            File.WriteAllBytes(path, new byte[0]);
            var storage = Storage("machine-id", oldMac);
            bool legacy;
            var keys = storage.Load(out legacy);
            Assert.AreEqual(0, keys.Count);
            storage.Save(SampleKeys());
        }

        [TestMethod]
        public void UnreadableFileCanBeSetAside()
        {
            File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 });
            var storage = Storage("machine-id", oldMac);
            bool legacy;
            Assert.ThrowsException<InvalidDataException>(() => storage.Load(out legacy));

            var moved = storage.SetAsideUnreadable();
            Assert.IsNotNull(moved);
            Assert.IsTrue(File.Exists(moved));
            Assert.IsFalse(File.Exists(path));

            var keys = storage.Load(out legacy);
            Assert.AreEqual(0, keys.Count);
            storage.Save(SampleKeys());
        }

        [TestMethod]
        public void MacEnumerationFailureUsesDefaultKey()
        {
            WriteLegacy(SampleKeys(), new byte[0]);
            var storage = new AuthKeyStorage(path, false, () => null,
                () => throw new System.Net.NetworkInformation.NetworkInformationException());
            bool legacy;
            var keys = storage.Load(out legacy);
            CollectionAssert.AreEqual(SampleKeys()["test"].Key, keys["test"].Key);
            storage.Save(keys);
        }
    }
}
