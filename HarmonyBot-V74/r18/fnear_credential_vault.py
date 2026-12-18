"""Portable authenticated encryption for Linux/Android OAuth records."""
from getpass import GetPassWarning, getpass
import os
from pathlib import Path
import stat
import sys
import warnings

MAGIC = b"HarmonyBotOAuth\x01"
MAX_RECORD = 96 * 1024


class VaultError(Exception):
    pass


def hidden_input(label):
    if not sys.stdin.isatty():
        raise VaultError("OWNER_TERMINAL_REQUIRED")
    with warnings.catch_warnings():
        warnings.simplefilter("error", GetPassWarning)
        try:
            return getpass(label)
        except GetPassWarning:
            raise VaultError("SECURE_INPUT_UNAVAILABLE") from None


def check_private_dir(path):
    path.mkdir(mode=0o700, parents=True, exist_ok=True)
    metadata = path.lstat()
    if not stat.S_ISDIR(metadata.st_mode):
        raise VaultError("VAULT_DIRECTORY_INVALID")
    if os.name != "nt" and (metadata.st_uid != os.getuid() or metadata.st_mode & 0o077):
        raise VaultError("VAULT_DIRECTORY_PERMISSIONS")


def portable_protector():
    from cryptography.exceptions import InvalidTag
    from cryptography.hazmat.primitives.ciphers.aead import AESGCM
    from cryptography.hazmat.primitives.kdf.scrypt import Scrypt

    # Securely provision this outside the filesystem containing the vault, or
    # use the owner's hidden passphrase prompt. It never enters a command line.
    password = os.environ.get("HARMONYBOT_VAULT_PASSPHRASE")
    if password is None:
        password = hidden_input("HarmonyBot vault passphrase: ")
    if len(password) < 20 or len(password.encode()) > 1024:
        raise VaultError("VAULT_PASSPHRASE_LENGTH")

    def protect(payload, decrypt=False):
        if len(payload) > MAX_RECORD:
            raise VaultError("VAULT_RECORD_TOO_LARGE")
        if decrypt:
            offset = len(MAGIC)
            if not payload.startswith(MAGIC) or len(payload) < offset + 44:
                raise VaultError("VAULT_RECORD_FORMAT")
            salt, nonce = payload[offset:offset + 16], payload[offset + 16:offset + 28]
        else:
            salt, nonce = os.urandom(16), os.urandom(12)
        header = MAGIC + salt + nonce
        key = Scrypt(salt=salt, length=32, n=2**17, r=8, p=1).derive(password.encode())
        cipher = AESGCM(key)
        if decrypt:
            try:
                return cipher.decrypt(nonce, payload[len(header):], header)
            except InvalidTag:
                raise VaultError("VAULT_AUTHENTICATION_FAILED") from None
        return header + cipher.encrypt(nonce, payload, header)

    return protect


def default_unix_root():
    return Path.home() / ".local" / "state" / "HarmonyBot" / "OpenAPI"
