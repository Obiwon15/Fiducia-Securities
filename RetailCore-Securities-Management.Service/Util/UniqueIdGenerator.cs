using System;
using System.Security.Cryptography;

namespace RetailCore_Securities_Management.Service.Util
{
    public class UniqueIdGenerator
    {
        public static string GetUniqueIdentifier(int length)
        {
            string datePart = DateTime.Now.ToString("yyMMddHHmm");
            string randomSuffix = GenerateAlphaNumeric(length);
            return datePart + randomSuffix;
        }

        private static string GenerateAlphaNumeric(int length)
        {
            const string chars = "abcdefghijklmnopqrstuvwxyz0123456789";
            var bytes = new byte[length];
            RandomNumberGenerator.Fill(bytes);
            var result = new char[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = chars[bytes[i] % chars.Length];
            }
            return new string(result);
        }
    }
}

