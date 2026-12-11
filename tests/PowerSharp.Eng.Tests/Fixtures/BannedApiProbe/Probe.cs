// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
namespace Probe;
public static class Banned
{
    public static void Uses(string s, Expression<Func<int>> e, LambdaExpression le, DateTime dt, DateTimeOffset dto, Func<AssemblyName, Assembly?> fa, Func<Assembly?, string, bool, Type?> ft, DebugInfoGenerator dig, byte[] bytes, System.Collections.Generic.IEnumerable<string> args)
    {
        _ = new System.Reflection.Emit.DynamicMethod("x", typeof(int), Type.EmptyTypes); // E:N:System.Reflection.Emit
        _ = le.Compile(); // E:M:System.Linq.Expressions.LambdaExpression.Compile
        _ = le.Compile(true); // E:M:System.Linq.Expressions.LambdaExpression.Compile(System.Boolean)
        _ = le.Compile(dig); // E:M:System.Linq.Expressions.LambdaExpression.Compile(System.Runtime.CompilerServices.DebugInfoGenerator)
        _ = e.Compile(); // E:M:System.Linq.Expressions.Expression`1.Compile
        _ = e.Compile(true); // E:M:System.Linq.Expressions.Expression`1.Compile(System.Boolean)
        _ = e.Compile(dig); // E:M:System.Linq.Expressions.Expression`1.Compile(System.Runtime.CompilerServices.DebugInfoGenerator)
        _ = typeof(ModuleInitializerAttribute); // E:T:System.Runtime.CompilerServices.ModuleInitializerAttribute
        _ = Activator.CreateInstance(typeof(object)); // E:T:System.Activator
        _ = Type.GetType(s); // E:M:System.Type.GetType(System.String)
        _ = Type.GetType(s, false); // E:M:System.Type.GetType(System.String,System.Boolean)
        _ = Type.GetType(s, false, false); // E:M:System.Type.GetType(System.String,System.Boolean,System.Boolean)
        _ = Type.GetType(s, fa, ft); // E:M:System.Type.GetType(System.String,System.Func{System.Reflection.AssemblyName,System.Reflection.Assembly},System.Func{System.Reflection.Assembly,System.String,System.Boolean,System.Type})
        _ = Type.GetType(s, fa, ft, false); // E:M:System.Type.GetType(System.String,System.Func{System.Reflection.AssemblyName,System.Reflection.Assembly},System.Func{System.Reflection.Assembly,System.String,System.Boolean,System.Type},System.Boolean)
        _ = Type.GetType(s, fa, ft, false, false); // E:M:System.Type.GetType(System.String,System.Func{System.Reflection.AssemblyName,System.Reflection.Assembly},System.Func{System.Reflection.Assembly,System.String,System.Boolean,System.Type},System.Boolean,System.Boolean)
        _ = Type.GetTypeFromProgID(s); // E:M:System.Type.GetTypeFromProgID(System.String)
        _ = Type.GetTypeFromProgID(s, false); // E:M:System.Type.GetTypeFromProgID(System.String,System.Boolean)
        _ = Type.GetTypeFromProgID(s, s); // E:M:System.Type.GetTypeFromProgID(System.String,System.String)
        _ = Type.GetTypeFromProgID(s, s, false); // E:M:System.Type.GetTypeFromProgID(System.String,System.String,System.Boolean)
        _ = Type.GetTypeFromCLSID(Guid.Empty); // E:M:System.Type.GetTypeFromCLSID(System.Guid)
        _ = Type.GetTypeFromCLSID(Guid.Empty, false); // E:M:System.Type.GetTypeFromCLSID(System.Guid,System.Boolean)
        _ = Type.GetTypeFromCLSID(Guid.Empty, s); // E:M:System.Type.GetTypeFromCLSID(System.Guid,System.String)
        _ = Type.GetTypeFromCLSID(Guid.Empty, s, false); // E:M:System.Type.GetTypeFromCLSID(System.Guid,System.String,System.Boolean)
        _ = Assembly.Load(s); // E:M:System.Reflection.Assembly.Load(System.String)
        _ = Assembly.Load(new AssemblyName(s)); // E:M:System.Reflection.Assembly.Load(System.Reflection.AssemblyName)
        _ = Assembly.Load(bytes); // E:M:System.Reflection.Assembly.Load(System.Byte[])
        _ = Assembly.Load(bytes, bytes); // E:M:System.Reflection.Assembly.Load(System.Byte[],System.Byte[])
        _ = Assembly.LoadFrom(s); // E:M:System.Reflection.Assembly.LoadFrom(System.String)
        _ = Assembly.LoadFrom(s, bytes, System.Configuration.Assemblies.AssemblyHashAlgorithm.None); // E:M:System.Reflection.Assembly.LoadFrom(System.String,System.Byte[],System.Configuration.Assemblies.AssemblyHashAlgorithm)
        _ = Assembly.UnsafeLoadFrom(s); // E:M:System.Reflection.Assembly.UnsafeLoadFrom(System.String)
        _ = Assembly.LoadFile(s); // E:M:System.Reflection.Assembly.LoadFile(System.String)
        _ = typeof(Banned).Assembly.GetTypes(); // E:M:System.Reflection.Assembly.GetTypes
        _ = typeof(Banned).Assembly.GetExportedTypes(); // E:M:System.Reflection.Assembly.GetExportedTypes
        _ = AppDomain.CurrentDomain.GetAssemblies(); // E:M:System.AppDomain.GetAssemblies
        _ = System.Runtime.Loader.AssemblyLoadContext.Default; // E:T:System.Runtime.Loader.AssemblyLoadContext
        _ = new System.Xml.Serialization.XmlSerializer(typeof(int)); // E:T:System.Xml.Serialization.XmlSerializer
        _ = new System.Runtime.Serialization.DataContractSerializer(typeof(int)); // E:T:System.Runtime.Serialization.DataContractSerializer
        _ = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(int)); // E:T:System.Runtime.Serialization.Json.DataContractJsonSerializer
        _ = new System.Diagnostics.Process().Start(); // E:M:System.Diagnostics.Process.Start
        _ = System.Diagnostics.Process.Start(s); // E:M:System.Diagnostics.Process.Start(System.String)
        _ = System.Diagnostics.Process.Start(s, s); // E:M:System.Diagnostics.Process.Start(System.String,System.String)
        _ = System.Diagnostics.Process.Start(s, args); // E:M:System.Diagnostics.Process.Start(System.String,System.Collections.Generic.IEnumerable{System.String})
        _ = System.Diagnostics.Process.Start(default(System.Diagnostics.ProcessStartInfo)!); // E:M:System.Diagnostics.Process.Start(System.Diagnostics.ProcessStartInfo)
        _ = typeof(System.Diagnostics.ProcessStartInfo); // E:T:System.Diagnostics.ProcessStartInfo
        _ = new System.Net.Http.HttpClient(); // E:T:System.Net.Http.HttpClient
        _ = new System.Net.Http.SocketsHttpHandler(); // E:T:System.Net.Http.SocketsHttpHandler
#pragma warning disable SYSLIB0014
        _ = new System.Net.WebClient(); // E:T:System.Net.WebClient
        _ = System.Net.WebRequest.Create(s); // E:T:System.Net.WebRequest
#pragma warning restore SYSLIB0014
        _ = new System.Net.Sockets.Socket(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp); // E:T:System.Net.Sockets.Socket
        _ = new System.Net.Sockets.TcpClient(); // E:T:System.Net.Sockets.TcpClient
        _ = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Any, 1); // E:T:System.Net.Sockets.TcpListener
        _ = new System.Net.Sockets.UdpClient(); // E:T:System.Net.Sockets.UdpClient
        _ = System.Net.Dns.GetHostName(); // E:T:System.Net.Dns
        _ = Microsoft.Win32.Registry.CurrentUser; // E:T:Microsoft.Win32.Registry
        _ = Microsoft.Win32.Registry.CurrentUser.Name; // E:T:Microsoft.Win32.RegistryKey
        _ = typeof(ComProbe); // NOT-BANNED:typeof of a COM type itself is fine, the attribute is the use
        _ = typeof(System.Runtime.InteropServices.Marshalling.GeneratedComInterfaceAttribute); // E:T:System.Runtime.InteropServices.Marshalling.GeneratedComInterfaceAttribute
        _ = System.Drawing.Color.Red; // E:N:System.Drawing
        _ = DateTime.Now; // E:P:System.DateTime.Now
        _ = DateTime.UtcNow; // E:P:System.DateTime.UtcNow
        _ = DateTime.Today; // E:P:System.DateTime.Today
        _ = DateTimeOffset.Now; // E:P:System.DateTimeOffset.Now
        _ = DateTimeOffset.UtcNow; // E:P:System.DateTimeOffset.UtcNow
        _ = TimeZoneInfo.Local; // E:P:System.TimeZoneInfo.Local
        _ = dt.ToLocalTime(); // E:M:System.DateTime.ToLocalTime
        _ = dto.ToLocalTime(); // E:M:System.DateTimeOffset.ToLocalTime
        _ = Guid.NewGuid(); // E:M:System.Guid.NewGuid
        _ = Random.Shared; // E:P:System.Random.Shared
        _ = new Random(); // E:M:System.Random.#ctor
        _ = new Random(1); // NOT-BANNED:System.Random.#ctor(int)
        _ = CultureInfo.CurrentCulture; // E:P:System.Globalization.CultureInfo.CurrentCulture
        _ = CultureInfo.CurrentUICulture; // E:P:System.Globalization.CultureInfo.CurrentUICulture
        _ = CultureInfo.InstalledUICulture; // E:P:System.Globalization.CultureInfo.InstalledUICulture
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; // E:P:System.Globalization.CultureInfo.DefaultThreadCurrentCulture
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture; // E:P:System.Globalization.CultureInfo.DefaultThreadCurrentUICulture
        _ = System.Threading.Thread.CurrentThread.CurrentCulture; // E:P:System.Threading.Thread.CurrentCulture
        _ = System.Threading.Thread.CurrentThread.CurrentUICulture; // E:P:System.Threading.Thread.CurrentUICulture
        _ = StringComparer.CurrentCulture; // E:P:System.StringComparer.CurrentCulture
        _ = StringComparer.CurrentCultureIgnoreCase; // E:P:System.StringComparer.CurrentCultureIgnoreCase
        _ = StringComparison.CurrentCulture; // E:F:System.StringComparison.CurrentCulture
        _ = StringComparison.CurrentCultureIgnoreCase; // E:F:System.StringComparison.CurrentCultureIgnoreCase
        _ = new System.IO.StringWriter(); // E:M:System.IO.StringWriter.#ctor
        _ = new System.IO.StringWriter(new System.Text.StringBuilder()); // E:M:System.IO.StringWriter.#ctor(System.Text.StringBuilder)
        _ = new System.IO.StringWriter(CultureInfo.InvariantCulture); // NOT-BANNED:System.IO.StringWriter.#ctor(IFormatProvider)
        Environment.SetEnvironmentVariable(s, s); // E:M:System.Environment.SetEnvironmentVariable(System.String,System.String)
        Environment.SetEnvironmentVariable(s, s, EnvironmentVariableTarget.Process); // E:M:System.Environment.SetEnvironmentVariable(System.String,System.String,System.EnvironmentVariableTarget)
        AppContext.SetSwitch(s, true); // E:M:System.AppContext.SetSwitch(System.String,System.Boolean)
        _ = DateTime.UnixEpoch; // NOT-BANNED:control
    }

    [System.Runtime.InteropServices.ComImport] // E:T:System.Runtime.InteropServices.ComImportAttribute
    [System.Runtime.InteropServices.Guid("00000000-0000-0000-0000-000000000001")]
    private interface ComProbe;
}
