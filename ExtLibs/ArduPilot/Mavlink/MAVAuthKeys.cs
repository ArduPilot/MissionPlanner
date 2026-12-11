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
                if (legacy && Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    try { storage.Save(Keys); }
                    catch (Exception ex) { log.Error("Failed to migrate signing keys", ex); }
                }
            }
            catch (Exception ex)
            {
                LoadFailed = true;
                log.Error(ex);
            }
        }

        private static string GetMachineId()
        {
            using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                return key?.GetValue("MachineGuid") as string;
        }

        private static IEnumerable<byte[]> GetMacAddresses()
        {
            return NetworkInterface.GetAllNetworkInterfaces().Select(nic => nic.GetPhysicalAddress().GetAddressBytes());
        }
    }

    internal sealed class AuthKeyStorage
    {
        private static readonly byte[] Header = Encoding.ASCII.GetBytes("MPAuthKeysV1\r\n");
        private readonly string path;
        private readonly bool useMachineId;
        private readonly Func<string> machineId;
        private readonly Func<IEnumerable<byte[]>> macAddresses;
        private bool loaded;

        internal AuthKeyStorage(string path, bool useMachineId, Func<string> machineId, Func<IEnumerable<byte[]>> macAddresses)
        {
            this.path = path;
            this.useMachineId = useMachineId;
            this.machineId = machineId;
            this.macAddresses = macAddresses;
        }

        private static DataContractSerializer Serializer()
        {
            return new DataContractSerializer(typeof(MAVAuthKeys.AuthKeys), new[] { typeof(MAVAuthKeys.AuthKey) });
        }

        private SymmetricAlgorithm MachineAlgorithm()
        {
            var id = machineId();
            if (string.IsNullOrWhiteSpace(id))
                throw new InvalidOperationException("Windows machine ID is unavailable.");

            using (var sha = SHA256.Create())
            {
                var algorithm = new RijndaelManaged { Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7 };
                algorithm.Key = sha.ComputeHash(Encoding.UTF8.GetBytes("MissionPlanner.AuthKeys.Key:" + id));
                return algorithm;
            }
        }

        internal MAVAuthKeys.AuthKeys Load(out bool legacy)
        {
            loaded = false;
            var keys = LoadCore(out legacy);
            loaded = true;
            return keys;
        }

        private MAVAuthKeys.AuthKeys LoadCore(out bool legacy)
        {
            legacy = false;
            if (!File.Exists(path))
                return new MAVAuthKeys.AuthKeys();

            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= Header.Length && bytes.Take(Header.Length).SequenceEqual(Header))
            {
                using (var algorithm = MachineAlgorithm())
                {
                    int ivLength = algorithm.BlockSize / 8;
                    if (bytes.Length < Header.Length + ivLength)
                        throw new InvalidDataException("Invalid signing key file.");
                    algorithm.IV = bytes.Skip(Header.Length).Take(ivLength).ToArray();
                    return Read(bytes, Header.Length + ivLength, algorithm);
                }
            }

            legacy = true;
            Exception failure = null;
            foreach (var mac in macAddresses().Concat(new[] { new byte[0] }))
            {
                try
                {
                    using (var crypto = new Crypto(mac))
                        return Read(bytes, 0, crypto.algorithm);
                }
                catch (Exception ex) when (ex is CryptographicException || ex is SerializationException || ex is System.Xml.XmlException)
                {
                    failure = ex;
                }
            }
            throw new InvalidDataException("Unable to decrypt the existing signing keys.", failure);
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

        internal void Save(MAVAuthKeys.AuthKeys keys)
        {
            if (!loaded)
                throw new InvalidOperationException("Signing keys could not be loaded; the original file will not be overwritten.");

            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var crypto = useMachineId ? null : new Crypto(macAddresses().FirstOrDefault()))
                using (var algorithm = useMachineId ? MachineAlgorithm() : crypto.algorithm)
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    if (useMachineId)
                    {
                        stream.Write(Header, 0, Header.Length);
                        var iv = algorithm.IV;
                        stream.Write(iv, 0, iv.Length);
                    }
                    using (var encrypt = new CryptoStream(stream, algorithm.CreateEncryptor(), CryptoStreamMode.Write))
                        Serializer().WriteObject(encrypt, keys);
                }

                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
    }
}
