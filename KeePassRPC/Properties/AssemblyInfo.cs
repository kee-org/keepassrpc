using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// General assembly properties
[assembly: AssemblyTitle("KeePassRPC")]
[assembly: AssemblyDescription("A Remote Procedure Call (RPC) server for KeePass. Used by the Kee browser extension.")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("Kee Vault Ltd")]
[assembly: AssemblyProduct("KeePass Plugin")]
[assembly: AssemblyCopyright("Copyright © 2024 Chris Tomlinson")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

// Allow the unit test project to exercise internal types
[assembly: InternalsVisibleTo("KeePassRPCTest")]

// COM settings
[assembly: ComVisible(false)]

// Assembly GUID
[assembly: Guid("89631AAE-8DE6-4593-8DAB-AB28490A490A")]

// Assembly version information
[assembly: AssemblyVersion("2.0.2.0")]
[assembly: AssemblyFileVersion("2.0.2.0")] // also change AssemblyVersion and PluginVersion in KeePassRPCExt.cs!
