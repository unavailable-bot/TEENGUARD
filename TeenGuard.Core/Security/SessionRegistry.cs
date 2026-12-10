using System.Security.Cryptography;
using TeenGuard.Core.Contracts;

namespace TeenGuard.Core.Security;

public sealed class SessionRegistry
{
    public static readonly TimeSpan SessionLifetime =
        TimeSpan.FromMinutes(5);

    private readonly TimeProvider _clock;

    private string? _token;

    private ProfileInfo? _profile;

    private long _createdAt;

    public SessionRegistry(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
    }

    public string Issue(ProfileInfo profile)
    {
        _token = Convert.ToHexString(
            RandomNumberGenerator.GetBytes(32));

        _profile = profile;

        _createdAt = _clock.GetTimestamp();

        return _token;
    }

    public ProfileInfo? Resolve(string? token)
    {
        if (_token is null ||
            _profile is null ||
            string.IsNullOrEmpty(token))
        {
            return null;
        }

        if (_clock.GetElapsedTime(_createdAt)
            >= SessionLifetime)
        {
            RevokeAll();

            return null;
        }

        if (!string.Equals(
                _token,
                token,
                StringComparison.Ordinal))
        {
            return null;
        }

        return _profile;
    }

    public void Revoke(string? token)
    {
        if (Resolve(token) is not null)
        {
            RevokeAll();
        }
    }

    public void RevokeAll()
    {
        _token = null;

        _profile = null;

        _createdAt = 0;
    }
}