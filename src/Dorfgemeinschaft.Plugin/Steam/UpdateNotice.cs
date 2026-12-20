using System;
using Dorfgemeinschaft.Plugin.Updates;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>What the update lines of the screen show: from <see cref="UpdateService"/>.</summary>
internal sealed class UpdateNotice
{
    public UpdateNotice(string version, bool starting, bool failed, Action begin, Action open)
    {
        Version = version;
        Starting = starting;
        Failed = failed;
        Begin = begin;
        Open = open;
    }

    public string Version { get; }

    public bool Starting { get; }

    public bool Failed { get; }

    public Action Begin { get; }

    public Action Open { get; }

    /// <summary>The notice while an update blocks play; null otherwise.</summary>
    public static UpdateNotice? Of(UpdateService? updates) =>
        updates != null && (updates.Result.BlocksPlay || updates.Starting) && updates.Result.Latest != null
            ? new UpdateNotice(updates.Result.Latest.Version.ToString(), updates.Starting, updates.Failed, updates.BeginUpdate, updates.OpenReleasePage)
            : null;
}
