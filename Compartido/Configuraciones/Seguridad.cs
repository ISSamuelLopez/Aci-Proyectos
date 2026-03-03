using System.Security.Cryptography;
using System.Text;

namespace Compartido.Configuraciones
{
    public static class Seguridad
    {
        private static readonly byte[] _key = Convert.FromBase64String("N9EIBcH7qCyA3+Kt+gG6B4a2SFS57b9LmhbmF1iTL9A=");
        private static string key = "2Co_NN3_kT4%QeRuI=098_ASDFGghjkl123&%MNBVzxcvblkj5678KJHGfd&_asdfGHJpoiUYTRqwe=#$%45609812olikujyhtgXCVBNrfedwsAQmjuNHYbgtVFRcdeXSWzaq";

        public static string Encriptar(string textoPlano)
        {
            byte[] plaintextBytes = Encoding.UTF8.GetBytes(textoPlano);
            byte[] nonce = RandomNumberGenerator.GetBytes(12); // 96-bit nonce
            byte[] ciphertext = new byte[plaintextBytes.Length];
            byte[] tag = new byte[16]; // 128-bit tag

            using var aesGcm = new AesGcm(_key, 16);
            aesGcm.Encrypt(nonce, plaintextBytes, ciphertext, tag);

            // Juntamos todo: nonce + tag + data
            byte[] encryptedData = new byte[nonce.Length + tag.Length + ciphertext.Length];
            Buffer.BlockCopy(nonce, 0, encryptedData, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, encryptedData, nonce.Length, tag.Length);
            Buffer.BlockCopy(ciphertext, 0, encryptedData, nonce.Length + tag.Length, ciphertext.Length);

            return Convert.ToBase64String(encryptedData);
        }

        public static string DesEncriptarV2(string textoCifrado)
        {
            byte[] encryptedData = Convert.FromBase64String(textoCifrado);

            byte[] nonce = new byte[12];
            byte[] tag = new byte[16];
            byte[] ciphertext = new byte[encryptedData.Length - nonce.Length - tag.Length];

            Buffer.BlockCopy(encryptedData, 0, nonce, 0, nonce.Length);
            Buffer.BlockCopy(encryptedData, nonce.Length, tag, 0, tag.Length);
            Buffer.BlockCopy(encryptedData, nonce.Length + tag.Length, ciphertext, 0, ciphertext.Length);

            byte[] plaintext = new byte[ciphertext.Length];

            using var aesGcm = new AesGcm(_key, 16);
            aesGcm.Decrypt(nonce, ciphertext, tag, plaintext);

            return Encoding.UTF8.GetString(plaintext);
        }

        public static string DesEncriptar(string texto)
        {
            try
            {
                byte[] decryptedBytes = Convert.FromBase64String(texto);
                byte[] passwordBytesdecrypt = Encoding.UTF8.GetBytes(key);
                passwordBytesdecrypt = SHA256.Create().ComputeHash(passwordBytesdecrypt);
                byte[] saltBytes = new byte[] { 2, 1, 7, 3, 6, 4, 8, 5 };

                using (MemoryStream ms = new MemoryStream())
                {
                    using (RijndaelManaged AES = new RijndaelManaged())
                    {
                        AES.KeySize = 256;
                        AES.BlockSize = 128;

                        var rKey = new Rfc2898DeriveBytes(passwordBytesdecrypt, saltBytes, 1000);
                        AES.Key = rKey.GetBytes(AES.KeySize / 8);
                        AES.IV = rKey.GetBytes(AES.BlockSize / 8);

                        AES.Mode = CipherMode.CBC;

                        using (var cs = new CryptoStream(ms, AES.CreateDecryptor(), CryptoStreamMode.Write))
                        {
                            cs.Write(decryptedBytes, 0, decryptedBytes.Length);
                            cs.Close();
                        }
                        decryptedBytes = ms.ToArray();
                    }
                }

                return Encoding.UTF8.GetString(decryptedBytes);
            }
            catch (Exception Ex)
            {
                return Ex.Message;
            }
        }
    }
}