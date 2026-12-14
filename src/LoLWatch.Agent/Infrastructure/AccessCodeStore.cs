using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using LoLWatch.Core.Domain;

namespace LoLWatch.Agent.Infrastructure;

internal sealed class AccessCodeStore(string directory)
{
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;
    private readonly string _file = Path.Combine(directory, "acces");

    public static AccessCodeStore ForCurrentUser()
    {
        if (OperatingSystem.IsWindows())
            return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoLWatch-Prof"));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
            return new(Path.Combine(home, "Library", "Application Support", "LoLWatch"));
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return new(Path.Combine(!string.IsNullOrEmpty(config) && Path.IsPathFullyQualified(config)
            ? config : Path.Combine(home, ".config"), "lolwatch"));
    }

    public string? Read()
    {
        if (!File.Exists(_file)) return null;
        if (new FileInfo(_file).Length > 8192 || new FileInfo(_file).LinkTarget is not null
            || new DirectoryInfo(directory).LinkTarget is not null
            || (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(_file) != PrivateFile
                || File.GetUnixFileMode(directory) != PrivateDirectory)))
            throw new AgentException("Fichier d’accès non conforme. Remplace le code de la séance.");
        var bytes = File.ReadAllBytes(_file);
        if (OperatingSystem.IsWindows()) bytes = Transform(bytes, protect: false);
        try { return Encoding.UTF8.GetString(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void Clear()
    {
        if (new DirectoryInfo(directory).LinkTarget is not null)
            throw new AgentException("Le dossier d’accès ne peut pas être un lien symbolique.");
        if (File.Exists(_file)) File.Delete(_file);
    }

    public void Save(string code)
    {
        if (new DirectoryInfo(directory).LinkTarget is not null)
            throw new AgentException("Le dossier d’accès ne peut pas être un lien symbolique.");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(directory);
        else
        {
            Directory.CreateDirectory(directory, PrivateDirectory);
            File.SetUnixFileMode(directory, PrivateDirectory);
            options.UnixCreateMode = PrivateFile;
        }

        var temporary = _file + "." + Guid.NewGuid().ToString("N");
        var bytes = Encoding.UTF8.GetBytes(code);
        try
        {
            using (var stream = new FileStream(temporary, options))
            {
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(stream.SafeFileHandle, PrivateFile);
                stream.Write(OperatingSystem.IsWindows() ? Transform(bytes, protect: true) : bytes);
            }
            File.Move(temporary, _file, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            File.Delete(temporary);
        }
    }

    // DPAPI with CRYPTPROTECT_UI_FORBIDDEN only. No machine-wide key or interactive dialog.
    private static byte[] Transform(byte[] bytes, bool protect)
    {
        var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var input = new Blob { Size = bytes.Length, Data = pinned.AddrOfPinnedObject() };
            Blob output;
            var success = protect
                ? CryptProtectData(ref input, 0, 0, 0, 0, 1, out output)
                : CryptUnprotectData(ref input, 0, 0, 0, 0, 1, out output);
            if (!success) throw new AgentException("Échec du chiffrement ou de la lecture du code pour ce compte Windows.");
            try
            {
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally
            {
                if (!protect) Marshal.Copy(new byte[output.Size], 0, output.Data, output.Size);
                _ = LocalFree(output.Data);
            }
        }
        finally { pinned.Free(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Size; public nint Data; }

    [DllImport("crypt32.dll")]
    private static extern bool CryptProtectData(ref Blob input, nint description, nint entropy, nint reserved,
        nint prompt, int flags, out Blob output);
    [DllImport("crypt32.dll")]
    private static extern bool CryptUnprotectData(ref Blob input, nint description, nint entropy, nint reserved,
        nint prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
}
