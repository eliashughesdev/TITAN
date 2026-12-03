using System.Collections.Concurrent;

namespace TitanMDM.Api.Security.Hardening;

/// <summary>
/// Bloqueo progresivo por cuenta ante intentos fallidos de login.
///
/// Se mantiene en memoria (no escribe en la base de datos ni modifica
/// usuarios): un reinicio del servicio limpia los contadores. Tras
/// MaxFailedAttempts fallos consecutivos la cuenta queda bloqueada
/// BaseLockoutSeconds; cada bloqueo siguiente duplica el tiempo hasta
/// MaxLockoutSeconds. Un login correcto reinicia el contador.
///
/// Configuracion: "Security:LoginLockout".
/// </summary>
public sealed class LoginLockoutOptions
{
    public const string SectionName = "Security:LoginLockout";

    public bool Enabled { get; init; } = true;

    public int MaxFailedAttempts { get; init; } = 5;

    public int BaseLockoutSeconds { get; init; } = 60;

    public int MaxLockoutSeconds { get; init; } = 900;

    /// <summary>Sin fallos durante este tiempo, el contador se olvida.</summary>
    public int FailureWindowMinutes { get; init; } = 30;
}

public sealed class LoginLockoutService
{
    private const int PruneThreshold = 10_000;

    private readonly ConcurrentDictionary<string, Entry> _entries =
        new(StringComparer.Ordinal);

    private readonly LoginLockoutOptions _options;
    private readonly TimeProvider _timeProvider;

    public LoginLockoutService(
        LoginLockoutOptions options,
        TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
    }

    public bool Enabled => _options.Enabled;

    public static string NormalizeKey(
        string? email)
    {
        return (email ?? string.Empty)
            .Trim()
            .ToLowerInvariant();
    }

    /// <summary>
    /// Devuelve el tiempo restante de bloqueo, o null si la cuenta puede
    /// intentar iniciar sesion.
    /// </summary>
    public TimeSpan? GetRemainingLockout(
        string email)
    {
        if (!_options.Enabled)
        {
            return null;
        }

        if (!_entries.TryGetValue(
                NormalizeKey(email),
                out var entry))
        {
            return null;
        }

        lock (entry)
        {
            var now = _timeProvider.GetUtcNow();

            if (entry.LockedUntil is { } until &&
                until > now)
            {
                return until - now;
            }

            return null;
        }
    }

    /// <summary>
    /// Registra un intento fallido. Devuelve el tiempo de bloqueo aplicado
    /// si este fallo provoco un bloqueo.
    /// </summary>
    public TimeSpan? RegisterFailure(
        string email)
    {
        if (!_options.Enabled)
        {
            return null;
        }

        PruneIfNeeded();

        var now = _timeProvider.GetUtcNow();

        var entry =
            _entries.GetOrAdd(
                NormalizeKey(email),
                _ => new Entry());

        lock (entry)
        {
            if (now - entry.LastFailure >
                TimeSpan.FromMinutes(Math.Max(1, _options.FailureWindowMinutes)))
            {
                entry.Failures = 0;
                entry.Lockouts = 0;
            }

            entry.LastFailure = now;
            entry.Failures++;

            if (entry.Failures < Math.Max(1, _options.MaxFailedAttempts))
            {
                return null;
            }

            var seconds =
                Math.Min(
                    Math.Max(1, _options.MaxLockoutSeconds),
                    Math.Max(1, _options.BaseLockoutSeconds) *
                        Math.Pow(2, Math.Min(entry.Lockouts, 16)));

            var duration = TimeSpan.FromSeconds(seconds);

            entry.Lockouts++;
            entry.Failures = 0;
            entry.LockedUntil = now + duration;

            return duration;
        }
    }

    public void RegisterSuccess(
        string email)
    {
        _entries.TryRemove(
            NormalizeKey(email),
            out _);
    }

    private void PruneIfNeeded()
    {
        if (_entries.Count < PruneThreshold)
        {
            return;
        }

        var cutoff =
            _timeProvider.GetUtcNow() -
            TimeSpan.FromMinutes(Math.Max(1, _options.FailureWindowMinutes));

        foreach (var pair in _entries)
        {
            if (pair.Value.LastFailure < cutoff &&
                (pair.Value.LockedUntil is null ||
                 pair.Value.LockedUntil < _timeProvider.GetUtcNow()))
            {
                _entries.TryRemove(pair.Key, out _);
            }
        }
    }

    private sealed class Entry
    {
        public int Failures;

        public int Lockouts;

        public DateTimeOffset LastFailure = DateTimeOffset.MinValue;

        public DateTimeOffset? LockedUntil;
    }
}
