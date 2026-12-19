namespace Dorfgemeinschaft.Updates;

/// <summary>
/// Public half of the key release manifests are signed with. Written by tools/make-signing-key.sh;
/// the private half never leaves the maintainer's machine.
/// </summary>
internal static class ReleaseKeys
{
    /// <summary>RSA-3072 modulus, big-endian, Base64.</summary>
    public const string OfficialModulus =
        "AMNQC14a/ZycpcxuLMvmtgcdsORWmgtowUDkO6boXjFNfzIrrfG3dIt6rD3koEIa1Y1FISRgZXPqRm7qXm7ro/HPqdHXHiIqoIoA0AxzMhTFw18N2wib4wEBgYkYnjz9cp9DrzjEM8WRpYrAYNmgVL8eyU/KzF8JV379BCKgC53aHWk8xmru2eG88TF6CQmMxwhYxNNJoRPoU5dNykloVMG/FV35lPMwX1XRKGQ3MxTlfbO10319NkxChbahfiaDhEx2qnYukax+bt75hhPj45xI7ab6OT148DbJHLjdukIQgFjwqUbIT9A1/hPY37lJuW13QLMaw5KXOCa232LS+B+SReJoMUoX8BBjUXN0MKKxY5pmVEVVvuNwM2vlsHIqNLN8HF7WW4vY96OXFd3FOGCWoWABYlXP1K4Hfx4iBvHZxeKIL0F2nLdAVxS/zpeiPxiqJ2VfAch3A92xD5DpvaidvP05PDyXxY3YqhNXtpaeoI0spwFj/G4FEcnF/kRXrw==";

    /// <summary>65537.</summary>
    public const string OfficialExponent = "AQAB";
}
