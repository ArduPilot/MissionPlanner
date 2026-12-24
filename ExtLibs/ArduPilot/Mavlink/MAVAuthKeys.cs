using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using log4net;
using Microsoft.Win32;
using MissionPlanner.Utilities;

[assembly: InternalsVisibleTo("MissionPlannerTests")]

namespace MissionPlanner.Mavlink
{
    public class MAVAuthKeys
    {
        private static readonly ILog log =
    LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        static readonly string keyfile = Settings.GetUserDataDirectory() + "authkeys.xml";
        static readonly AuthKeyStorage storage = new AuthKeyStorage(keyfile,
            Environment.OSVersion.Platform == PlatformID.Win32NT, GetMachineId, GetMacAddresses);
        public static bool LoadFailed { get; private set; }
        public static string LoadError { get; private set; }

        public static AuthKeys Keys = new AuthKeys();

        //https://msdn.microsoft.com/en-us/library/aa347850(v=vs.110).aspx

        [CollectionDataContract(ItemName = "AuthKeys", Namespace = "")]
        public class AuthKeys : Dictionary<string, AuthKey>
        {
        }

        [DataContract(Name = "AuthKey", Namespace = "")]
        public struct AuthKey
        {
            [DataMember()]
            public string Name;
            [DataMember()]
            public byte[] Key;
        }

        static MAVAuthKeys()
        {
            Load();
        }

        public static void AddKey(string name, string seed)
        {
            // sha the user input string
            using (SHA256CryptoServiceProvider signit = new SHA256CryptoServiceProvider())
            {
                var shauser = signit.ComputeHash(Encoding.UTF8.GetBytes(seed));
                Array.Resize(ref shauser, 32);

                Keys[name] = new AuthKey() {Key = shauser, Name = name};
            }
        }

        public static void Save()
        {
            if (LoadFailed)
                throw new InvalidOperationException("Signing keys could not be loaded; the original file will not be overwritten.");
            storage.Save(Keys);
        }

        internal static void Load()
        {
            try
            {
                bool legacy;
                Keys = storage.Load(out legacy);
                LoadFailed = false;
                LoadError = null;
                // migration writes a separate file; the legacy file is left untouched so older builds still work
                if (legacy && Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    try { storage.Save(Keys); }
                    catch (Exception ex) { log.Error("Failed to migrate signing keys", ex); }
                }
            }
            catch (Exception ex)
            {
                LoadFailed = true;
                LoadError = ex.Message;
                Keys = new AuthKeys();
                log.Error(ex);
            }
        }

        /// <summary>
        /// Rename an unreadable key file out of the way and reload, so the user can start over.
        /// Returns the new name of the set-aside file, or null if nothing was moved.
        /// </summary>
        public static string SetAsideUnreadableKeys()
        {
            var moved = storage.SetAsideUnreadable();
            Load();
            return moved;
        }

        private static string GetMachineId()
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                    return key?.GetValue("MachineGuid") as string;
            }
            catch (Exception ex)
            {
                log.Warn("Unable to read machine id", ex);
                return null;
            }
        }

        private static IEnumerable<byte[]> GetMacAddresses()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Select(nic => nic.GetPhysicalAddress().GetAddressBytes()).ToList();
            }
            catch (Exception ex)
            {
                log.Warn("Unable to enumerate network adapters", ex);
                return Enumerable.Empty<byte[]>();
            }
        }
    }

    internal sealed class AuthKeyStorage
    {
        private static readonly byte[] Header = Encoding.ASCII.GetBytes("MPAuthKeysV1\r\n");
        // legacy MAC-keyed file, still read/written by older Mission Planner builds
        private readonly string path;
        // machine-id keyed file, kept separate so a downgrade never sees a format it cannot read
        private readonly string v1Path;
        private readonly bool useMachineId;
        private readonly Func<string> machineId;
        private readonly Func<IEnumerable<byte[]>> macAddresses;
        private bool loaded;
        private string failedPath;

        internal AuthKeyStorage(string path, bool useMachineId, Func<string> machineId, Func<IEnumerable<byte[]>> macAddresses)
        {
            this.path = path;
            this.v1Path = path + ".v1";
            this.useMachineId = useMachineId;
            this.machineId = machineId;
            this.macAddresses = macAddresses;
        }

        internal string LegacyPath => path;
        internal string V1Path => v1Path;

        private static DataContractSerializer Serializer()
        {
            return new DataContractSerializer(typeof(MAVAuthKeys.AuthKeys), new[] { typeof(MAVAuthKeys.AuthKey) });
        }

        private string MachineIdOrNull()
        {
            try
            {
                var id = machineId();
                return string.IsNullOrWhiteSpace(id) ? null : id;
            }
            catch
            {
                return null;
            }
        }

        private List<byte[]> MacAddressesOrEmpty()
        {
            try
            {
                return (macAddresses() ?? Enumerable.Empty<byte[]>()).Where(a => a != null).ToList();
            }
            catch
            {
                return new List<byte[]>();
            }
        }

        private static SymmetricAlgorithm MachineAlgorithm(string id)
        {
            using (var sha = SHA256.Create())
            {
                var algorithm = new RijndaelManaged { Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7 };
                algorithm.Key = sha.ComputeHash(Encoding.UTF8.GetBytes("MissionPlanner.AuthKeys.Key:" + id));
                return algorithm;
            }
        }

        private static bool HasContent(string file)
        {
            return File.Exists(file) && new FileInfo(file).Length > 0;
        }

        private static bool IsDecryptFailure(Exception ex)
        {
            return ex is CryptographicException || ex is SerializationException ||
                   ex is System.Xml.XmlException || ex is InvalidCastException;
        }

        internal MAVAuthKeys.AuthKeys Load(out bool legacy)
        {
            loaded = false;
            failedPath = null;
            var keys = LoadCore(out legacy);
            loaded = true;
            return keys;
        }

        private MAVAuthKeys.AuthKeys LoadCore(out bool legacy)
        {
            legacy = false;
            if (HasContent(v1Path))
            {
                failedPath = v1Path;
                var id = MachineIdOrNull();
                if (id == null)
                    throw new InvalidDataException(
                        "The signing key file is tied to this computer's Windows machine ID, which could not be read.");

                var bytes = File.ReadAllBytes(v1Path);
                using (var algorithm = MachineAlgorithm(id))
                {
                    int ivLength = algorithm.BlockSize / 8;
                    if (bytes.Length < Header.Length + ivLength || !bytes.Take(Header.Length).SequenceEqual(Header))
                        throw new InvalidDataException("The signing key file is corrupt.");
                    algorithm.IV = bytes.Skip(Header.Length).Take(ivLength).ToArray();
                    try
                    {
                        return Read(bytes, Header.Length + ivLength, algorithm);
                    }
                    catch (Exception ex) when (IsDecryptFailure(ex))
                    {
                        throw new InvalidDataException(
                            "The signing key file could not be decrypted. It may have been copied from another computer, or be corrupt.", ex);
                    }
                }
            }

            // a missing or zero-length file (e.g. from an interrupted save) means no keys
            if (!HasContent(path))
                return new MAVAuthKeys.AuthKeys();

            legacy = true;
            failedPath = path;
            var legacyBytes = File.ReadAllBytes(path);
            Exception failure = null;
            foreach (var mac in MacAddressesOrEmpty().Concat(new[] { new byte[0] }))
            {
                try
                {
                    using (var crypto = new Crypto(mac))
                        return Read(legacyBytes, 0, crypto.algorithm);
                }
                catch (Exception ex) when (IsDecryptFailure(ex))
                {
                    failure = ex;
                }
            }
            throw new InvalidDataException(
                "The signing key file could not be decrypted with any current network adapter. It may be tied to a removed adapter, copied from another computer, or be corrupt.", failure);
        }

        private static MAVAuthKeys.AuthKeys Read(byte[] bytes, int offset, SymmetricAlgorithm algorithm)
        {
            using (var stream = new MemoryStream(bytes, offset, bytes.Length - offset))
            using (var decrypt = new CryptoStream(stream, algorithm.CreateDecryptor(), CryptoStreamMode.Read))
            {
                var keys = (MAVAuthKeys.AuthKeys)Serializer().ReadObject(decrypt);
                var buffer = new byte[256];
                while (decrypt.Read(buffer, 0, buffer.Length) != 0) { }
                return keys;
            }
        }

        /// <summary>
        /// Rename the file that failed to load so the user can start over. The file is kept, not deleted,
        /// so it can still be recovered (e.g. by reconnecting the original adapter and renaming it back).
        /// </summary>
        internal string SetAsideUnreadable()
        {
            if (loaded || failedPath == null || !File.Exists(failedPath))
                return null;
            var dest = failedPath + ".unreadable-" + DateTime.Now.ToString("yyyyMMddHHmmss");
            File.Move(failedPath, dest);
            failedPath = null;
            return dest;
        }

        internal void Save(MAVAuthKeys.AuthKeys keys)
        {
            if (!loaded)
                throw new InvalidOperationException("Signing keys could not be loaded; the original file will not be overwritten.");

            // fall back to the legacy MAC format when the machine id is unavailable (missing, access denied, wine)
            var id = useMachineId ? MachineIdOrNull() : null;
            var target = id != null ? v1Path : path;

            var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var crypto = id != null ? null : new Crypto(MacAddressesOrEmpty().FirstOrDefault()))
                using (var algorithm = id != null ? MachineAlgorithm(id) : crypto.algorithm)
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    if (id != null)
                    {
                        stream.Write(Header, 0, Header.Length);
                        var iv = algorithm.IV;
                        stream.Write(iv, 0, iv.Length);
                    }
                    using (var encrypt = new CryptoStream(stream, algorithm.CreateEncryptor(), CryptoStreamMode.Write))
                        Serializer().WriteObject(encrypt, keys);
                }

                if (File.Exists(target))
                {
                    try
                    {
                        File.Replace(temp, target, null);
                    }
                    catch (Exception ex) when (ex is IOException || ex is PlatformNotSupportedException)
                    {
                        // ReplaceFile is not supported on some network and FAT volumes
                        File.Copy(temp, target, true);
                    }
                }
                else
                {
                    File.Move(temp, target);
                }
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
    }
}
