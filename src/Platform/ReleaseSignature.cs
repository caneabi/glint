using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Glint
{
    // WinTrust checks the Authenticode signature and the PE digest. Our trust
    // decision is local to Glint: the signer must be the pinned release certificate.
    static class ReleaseSignature
    {
        const string Signer = "96675B266B42D75CD9FDBCB42607599BB29A7EAB1FB5A07CEA31012B8108A341";
        const int Reject = unchecked((int)0x800B0004);
        delegate int CheckChain(IntPtr provider, int error, uint flags, uint count, IntPtr signers, IntPtr arg);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class FileInfo
        {
            public int Size = Marshal.SizeOf(typeof(FileInfo));
            public string Path;
            public IntPtr Handle, Subject;
        }

        [StructLayout(LayoutKind.Sequential)]
        class Policy
        {
            public int Size = Marshal.SizeOf(typeof(Policy));
            public IntPtr SignerChain, TimestampChain;
            public CheckChain Check;
            public IntPtr Arg;
        }

        [StructLayout(LayoutKind.Sequential)]
        class TrustData
        {
            public int Size = Marshal.SizeOf(typeof(TrustData));
            public IntPtr Policy;
            public IntPtr Client;
            public int UI = 2, Revocation, Choice = 1; // WTD_UI_NONE, WTD_CHOICE_FILE
            public IntPtr File;
            public int Action;
            public IntPtr State, Url;
            public int Flags = 0x1000, Context; // WTD_CACHE_ONLY_URL_RETRIEVAL
            public IntPtr Settings;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SignerInfo
        {
            public int Size;
            public IntPtr Chain;
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern int WinVerifyTrust(IntPtr window, ref Guid action, [In] TrustData data);

        internal static bool Valid(string path)
        {
            var action = new Guid("fc451c16-ac75-11d1-b4b8-00c04fb66ea0"); // WINTRUST_ACTION_GENERIC_CHAIN_VERIFY
            bool matched = false;
            CheckChain check = (provider, error, flags, count, signers, arg) =>
            {
                if (error != 0 || count != 1 || signers == IntPtr.Zero) return Reject;
                try
                {
                    var signer = Marshal.PtrToStructure<SignerInfo>(Marshal.ReadIntPtr(signers));
                    using (var chain = new X509Chain(signer.Chain))
                    using (var sha = SHA256.Create())
                    {
                        var cert = chain.ChainElements[0].Certificate;
                        if (DateTime.Now < cert.NotBefore || DateTime.Now > cert.NotAfter) return Reject;
                        matched = BitConverter.ToString(sha.ComputeHash(cert.RawData)).Replace("-", "") == Signer;
                        return matched ? 0 : Reject;
                    }
                }
                catch (Exception) { return Reject; }
            };
            var file = new FileInfo { Path = path };
            var policy = new Policy { Check = check };
            var data = new TrustData { File = Marshal.AllocHGlobal(file.Size), Policy = Marshal.AllocHGlobal(policy.Size) };
            try
            {
                Marshal.StructureToPtr(file, data.File, false);
                Marshal.StructureToPtr(policy, data.Policy, false);
                return WinVerifyTrust(new IntPtr(-1), ref action, data) == 0 && matched;
            }
            finally
            {
                GC.KeepAlive(check);
                Marshal.DestroyStructure<FileInfo>(data.File);
                Marshal.FreeHGlobal(data.File);
                Marshal.FreeHGlobal(data.Policy);
            }
        }
    }
}
