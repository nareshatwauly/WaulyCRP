using System.Security.Cryptography;
using System.Text;
namespace Wauly_CRP.Services
{
    public class InvitationTokenService
    {
        public string GenerateToken()
        {
            byte[] tokenBytes = RandomNumberGenerator.GetBytes(32);

            return Convert.ToBase64String(tokenBytes)
                .Replace("+", "-")
                .Replace("/", "_")
                .Replace("=", "");
        }

        public string GetTokenHash(string token)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(token);

            byte[] hash = SHA256.HashData(bytes);

            return Convert.ToHexString(hash);
        }
    }
}
