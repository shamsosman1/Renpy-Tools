using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace RenpyTools
{
    /// <summary>
    /// Moves backups of saves between this computer and the user's phone, straight over the Wi-Fi.
    /// The phone shows a code with its address and a secret that is new each time. Everything is
    /// encrypted with that secret. Share.java is the other side.
    /// </summary>
    sealed class Share : IDisposable
    {
        const string Letters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        const int Port = 47615, Part = 1 << 20;
        const long Most = 500L << 20;

        readonly TcpClient client = new TcpClient();
        readonly Stream stream;
        readonly byte[] key, seal;
        long sent, got;

        /// <summary>The bytes of a code, or null. It takes what people type for letters that are not used.</summary>
        static byte[] Read(string code)
        {
            string clean = string.Concat(code.ToUpperInvariant().Where(char.IsLetterOrDigit)).Replace('O', '0').Replace('I', '1').Replace('L', '1');
            if (clean.Length != 16 || clean.Any(i => Letters.IndexOf(i) < 0)) return null;
            var all = new byte[10];
            for (int bit = 0; bit < 80; bit++)
                if ((Letters.IndexOf(clean[bit / 5]) >> (4 - bit % 5) & 1) == 1) all[bit / 8] |= (byte)(128 >> bit % 8);
            return all;
        }

        Share(string code)
        {
            byte[] all = Read(code);
            if (all == null) throw new Exception("This code is not complete. It has 16 letters and numbers.");
            var phone = new IPAddress(all.Take(4).ToArray());
            try
            {
                if (!client.ConnectAsync(phone, Port).Wait(6000)) throw new IOException();
            }
            catch (Exception e)
            {
                client.Close();
                App.Log("share: " + e.Message);
                throw new Exception("The phone does not answer. Both have to use the same Wi-Fi, and the page with the code has to stay open on the phone.");
            }
            client.ReceiveTimeout = client.SendTimeout = 30000;
            stream = client.GetStream();
            var salt = new byte[32];
            using (var random = RandomNumberGenerator.Create())
            {
                var mine = new byte[16];
                random.GetBytes(mine);
                mine.CopyTo(salt, 0);
            }
            stream.Write(salt, 0, 16);
            Fill(salt, 16, 16);
            byte[] secret = Encoding.UTF8.GetBytes(App.Hex(all.Skip(4).ToArray()));
            using (var both = new Rfc2898DeriveBytes(secret, salt, 100000, HashAlgorithmName.SHA256))
            {
                key = both.GetBytes(32);
                seal = both.GetBytes(32);
            }
        }

        public void Dispose()
        {
            client.Close();
        }

        void Fill(byte[] into, int from, int count)
        {
            while (count > 0)
            {
                int n = stream.Read(into, from, count);
                if (n <= 0) throw new Exception("The phone closed the connection. Look at the code again.");
                from += n;
                count -= n;
            }
        }

        byte[] Seal(char who, long number, byte[] data)
        {
            byte[] first = { (byte)who, (byte)(number >> 56), (byte)(number >> 48), (byte)(number >> 40), (byte)(number >> 32), (byte)(number >> 24), (byte)(number >> 16), (byte)(number >> 8), (byte)number };
            using (var mac = new HMACSHA256(seal)) return mac.ComputeHash(first.Concat(data).ToArray());
        }

        void Send(byte[] data, int length)
        {
            byte[] all;
            using (var aes = new AesCryptoServiceProvider { Key = key })
            {
                aes.GenerateIV();
                using (ICryptoTransform make = aes.CreateEncryptor()) all = aes.IV.Concat(make.TransformFinalBlock(data, 0, length)).ToArray();
            }
            byte[] size = { (byte)(all.Length >> 24), (byte)(all.Length >> 16), (byte)(all.Length >> 8), (byte)all.Length };
            stream.Write(size, 0, 4);
            stream.Write(all, 0, all.Length);
            stream.Write(Seal('C', sent++, all), 0, 32);
        }

        byte[] Receive()
        {
            var size = new byte[4];
            Fill(size, 0, 4);
            int length = size[0] << 24 | size[1] << 16 | size[2] << 8 | size[3];
            if (length < 32 || length > Part + 64) throw new Exception("This is not what was expected.");
            byte[] all = new byte[length], there = new byte[32];
            Fill(all, 0, length);
            Fill(there, 0, 32);
            byte[] want = Seal('P', got++, all);
            int wrong = 0;
            for (int i = 0; i < 32; i++) wrong |= want[i] ^ there[i];
            if (wrong != 0) throw new Exception("This is not what was expected.");
            using (var aes = new AesCryptoServiceProvider { Key = key, IV = all.Take(16).ToArray() })
            using (ICryptoTransform open = aes.CreateDecryptor()) return open.TransformFinalBlock(all, 16, length - 16);
        }

        void Say(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            Send(data, data.Length);
        }

        string Hear()
        {
            return Encoding.UTF8.GetString(Receive());
        }

        /// <summary>The name of the game that is open on the phone, and the size of its saves.</summary>
        public static Tuple<string, long> Look(string code)
        {
            using (var phone = new Share(code))
            {
                phone.Say("look");
                string[] said = phone.Hear().Split('\n');
                return Tuple.Create(said[0], long.Parse(said[1]));
            }
        }

        /// <summary>Fetches the saves of the phone into a new file.</summary>
        public static void Get(string code, string file)
        {
            using (var phone = new Share(code))
            {
                phone.Say("get");
                long left = long.Parse(phone.Hear());
                if (left <= 0 || left > Most) throw new Exception("The file is too big.");
                using (FileStream to = File.Create(file))
                    while (left > 0)
                    {
                        byte[] part = phone.Receive();
                        if (part.Length == 0 || part.Length > left) throw new Exception("This is not what was expected.");
                        to.Write(part, 0, part.Length);
                        left -= part.Length;
                    }
                phone.Say("ok");
            }
        }

        /// <summary>Sends a file with saves to the phone. Returns how many saves arrived.</summary>
        public static int Put(string code, string file)
        {
            using (var phone = new Share(code))
            using (FileStream from = File.OpenRead(file))
            {
                phone.Say("put");
                phone.Say(from.Length.ToString());
                var part = new byte[Part];
                for (int n; (n = from.Read(part, 0, Part)) > 0; ) phone.Send(part, n);
                string said = phone.Hear();
                if (!said.StartsWith("ok ")) throw new Exception("The phone could not use the file: " + (said.Length > 3 ? said.Substring(3) : said));
                return int.Parse(said.Substring(3));
            }
        }
    }
}
