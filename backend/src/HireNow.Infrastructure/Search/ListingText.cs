using System.Security.Cryptography;
using System.Text;

namespace HireNow.Infrastructure.Search;

internal static class ListingText
{
    internal static string Format(string title, string category, string description) 
    {
        return $"{title}\n{category}\n{description}";
    }
        
    internal static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
