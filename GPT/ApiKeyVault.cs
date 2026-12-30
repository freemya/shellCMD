using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GPT;

/// <summary>
/// Stores the user's provider key encrypted for the current Windows user.
/// The plaintext key is never written to the repository or a settings file.
/// </summary>
internal static class ApiKeyVault
{
    private static readonly string KeyPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GPT",
        "groq.key");

    public static bool HasKey => File.Exists(KeyPath);

    public static void Save(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("API Key 不能为空。", nameof(apiKey));

        byte[] plainBytes = Encoding.UTF8.GetBytes(apiKey.Trim());
        IntPtr inputMemory = Marshal.AllocHGlobal(plainBytes.Length);
        Marshal.Copy(plainBytes, 0, inputMemory, plainBytes.Length);

        var input = new DataBlob { Size = plainBytes.Length, Data = inputMemory };
        DataBlob output = default;

        try
        {
            if (!CryptProtectData(ref input, "GPT Groq API Key", IntPtr.Zero,
                    IntPtr.Zero, IntPtr.Zero, 0, out output))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            byte[] encrypted = new byte[output.Size];
            Marshal.Copy(output.Data, encrypted, 0, output.Size);

            Directory.CreateDirectory(Path.GetDirectoryName(KeyPath)!);
            File.WriteAllBytes(KeyPath, encrypted);
        }
        finally
        {
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            Marshal.FreeHGlobal(inputMemory);
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    public static string? Load()
    {
        if (!File.Exists(KeyPath)) return null;

        byte[] encrypted = File.ReadAllBytes(KeyPath);
        if (encrypted.Length == 0) return null;

        IntPtr inputMemory = Marshal.AllocHGlobal(encrypted.Length);
        Marshal.Copy(encrypted, 0, inputMemory, encrypted.Length);

        var input = new DataBlob { Size = encrypted.Length, Data = inputMemory };
        DataBlob output = default;
        IntPtr description = IntPtr.Zero;

        try
        {
            if (!CryptUnprotectData(ref input, out description, IntPtr.Zero,
                    IntPtr.Zero, IntPtr.Zero, 0, out output))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            byte[] plainBytes = new byte[output.Size];
            Marshal.Copy(output.Data, plainBytes, 0, output.Size);
            try
            {
                return Encoding.UTF8.GetString(plainBytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plainBytes);
            }
        }
        finally
        {
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            if (description != IntPtr.Zero) LocalFree(description);
            Marshal.FreeHGlobal(inputMemory);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn, string description, IntPtr optionalEntropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn, out IntPtr description, IntPtr optionalEntropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
