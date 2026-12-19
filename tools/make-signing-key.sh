#!/usr/bin/env bash
# Creates the key that release manifests are signed with (once per project), and writes its public half
# into the mod (src/Dorfgemeinschaft.Core/Updates/ReleaseKeys.cs) and tools/release-signing-key.pub.pem.
#
# The private key stays outside the repository: ${DORF_SIGNING_KEY:-~/.config/dorfgemeinschaft/release-signing-key.pem}.
# Keep a backup (password manager, offline medium). Without it no update can be signed, and players would have to
# install the next version by hand; whoever has it can sign updates that every player's mod accepts.
source "$(dirname "$0")/common.sh"

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
KEY="${DORF_SIGNING_KEY:-$HOME/.config/dorfgemeinschaft/release-signing-key.pem}"
PUB="$ROOT/tools/release-signing-key.pub.pem"
CS="$ROOT/src/Dorfgemeinschaft.Core/Updates/ReleaseKeys.cs"

if [ -e "$KEY" ]; then
  echo "Signing key exists: $KEY (not replaced)."
else
  mkdir -p "$(dirname "$KEY")"
  chmod 700 "$(dirname "$KEY")"
  (umask 077 && openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:3072 -out "$KEY" 2>/dev/null)
  echo "Signing key created: $KEY - back it up now."
fi
[ "$(stat -c %a "$KEY")" = 600 ] || die "$KEY must be readable by you only (chmod 600)"

openssl pkey -in "$KEY" -pubout -out "$PUB"
modulus_hex="$(openssl pkey -pubin -in "$PUB" -noout -text 2>/dev/null | sed -n '/^Modulus:/,/^Exponent:/p' | grep -v -e Modulus -e Exponent | tr -d ' \n:')"
exponent="$(openssl pkey -pubin -in "$PUB" -noout -text 2>/dev/null | sed -n 's/^Exponent: \([0-9]*\) .*/\1/p')"
[ "$exponent" = 65537 ] || die "unexpected public exponent '$exponent'"
modulus_b64="$(printf '%s' "$modulus_hex" | xxd -r -p | base64 -w0)"
cat > "$CS" <<EOF
namespace Dorfgemeinschaft.Updates;

/// <summary>
/// Public half of the key release manifests are signed with. Written by tools/make-signing-key.sh;
/// the private half never leaves the maintainer's machine.
/// </summary>
internal static class ReleaseKeys
{
    /// <summary>RSA-3072 modulus, big-endian, Base64.</summary>
    public const string OfficialModulus =
        "$modulus_b64";

    /// <summary>65537.</summary>
    public const string OfficialExponent = "AQAB";
}
EOF
echo "Public key written to $PUB and $CS."
