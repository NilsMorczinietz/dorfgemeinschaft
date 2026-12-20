namespace Dorfgemeinschaft.Protocol;

/// <summary>
/// Wire protocol version. Bump on every incompatible change to a network message.
/// Peers with a different value are rejected during the handshake.
/// </summary>
public static class ProtocolVersion
{
    public const int Current = 13;

    public static bool IsCompatible(int remote) => remote == Current;
}
