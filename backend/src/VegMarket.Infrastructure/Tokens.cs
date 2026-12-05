using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using VegMarket.Application;
using VegMarket.Domain;

namespace VegMarket.Infrastructure;

public sealed class Tokens(string signingKey, TimeProvider clock)
{
    public const string Issuer = "VegMarket";
    public const string Audience = "VegMarket.Android";
    public const string SessionClaim = "sid";

    public SymmetricSecurityKey Key { get; } = new(Convert.FromBase64String(signingKey));

    public static string NewRefreshToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));

    public TokenPair Issue(Session session, string refreshToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var access = new JwtSecurityToken(Issuer, Audience,
            [new Claim(JwtRegisteredClaimNames.Sub, session.UserId.ToString()),
             new Claim(SessionClaim, session.Id.ToString())],
            now, now.AddMinutes(10), new SigningCredentials(Key, SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(access), refreshToken);
    }
}
