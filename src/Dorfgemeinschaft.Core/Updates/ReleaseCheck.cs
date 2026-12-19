using System.Text;

namespace Dorfgemeinschaft.Updates;

/// <summary>What the check for a newer release found.</summary>
public enum UpdateState
{
    /// <summary>Not looked yet, or still waiting for the answer.</summary>
    Checking,

    /// <summary>The installed version is the newest (or newer, during development).</summary>
    UpToDate,

    /// <summary>A newer release exists: everyone must update before playing together.</summary>
    UpdateAvailable,

    /// <summary>No usable answer (offline, no release yet, damaged or unsigned manifest). Playing stays possible.</summary>
    Unknown,
}

/// <summary>The outcome of one check: the state, the newest release if valid, and why not otherwise.</summary>
public sealed class ReleaseCheckResult
{
    public ReleaseCheckResult(UpdateState state, ReleaseManifest? latest, string problem)
    {
        State = state;
        Latest = latest;
        Problem = problem;
    }

    public UpdateState State { get; }

    public ReleaseManifest? Latest { get; }

    /// <summary>Empty unless <see cref="State"/> is <see cref="UpdateState.Unknown"/>; for the log.</summary>
    public string Problem { get; }

    /// <summary>Hosting and joining wait for the update.</summary>
    public bool BlocksPlay => State == UpdateState.UpdateAvailable;
}

/// <summary>Judges the newest release's manifest against the installed version.</summary>
public static class ReleaseCheck
{
    public static ReleaseCheckResult Unknown(string problem) => new ReleaseCheckResult(UpdateState.Unknown, null, problem);

    /// <param name="installed">The running mod's version.</param>
    /// <param name="manifest">The downloaded <see cref="ReleaseManifest.FileName"/>.</param>
    /// <param name="signature">The downloaded <see cref="ReleaseManifest.SignatureFileName"/>.</param>
    /// <param name="key">The key releases are signed with (<see cref="ReleaseKey.Official"/>).</param>
    public static ReleaseCheckResult Evaluate(string installed, byte[]? manifest, byte[]? signature, ReleaseKey key)
    {
        if (!SemanticVersion.TryParse(installed, out var own))
        {
            return Unknown("installed version '" + installed + "' is not SemVer");
        }

        // The signature first: nothing of an unsigned manifest is looked at, not even its version.
        if (!ReleaseSignature.Verify(manifest, signature, key))
        {
            return Unknown("manifest signature invalid");
        }

        if (!ReleaseManifest.TryParse(manifest, out var latest, out var error))
        {
            return Unknown("manifest invalid (" + error + ")");
        }

        return new ReleaseCheckResult(latest!.Version > own ? UpdateState.UpdateAvailable : UpdateState.UpToDate, latest, string.Empty);
    }

    /// <summary>
    /// The same for the downloaded text files, as the game receives them: the manifest and the
    /// signature in Base64 (<see cref="ReleaseSignature.TryParseText"/>).
    /// </summary>
    public static ReleaseCheckResult Evaluate(string installed, string? manifest, string? signature, ReleaseKey key)
    {
        if (manifest == null || manifest.Length > ReleaseManifest.MaxBytes)
        {
            return Unknown("manifest missing or too long");
        }

        if (!ReleaseSignature.TryParseText(signature, out var signatureBytes))
        {
            return Unknown("signature file invalid");
        }

        // A manifest is printable ASCII, so this gives back exactly the bytes that were signed.
        return Evaluate(installed, Encoding.UTF8.GetBytes(manifest), signatureBytes, key);
    }
}
