using System.Runtime.InteropServices;

namespace REDbridge;

/// <summary>
/// The shared key store off Windows: the desktop's Secret Service (GNOME Keyring, or KWallet 5.97
/// and later), through libsecret, which every GNOME and KDE desktop has. One item per service, in the
/// default collection (the login keyring), with the attributes <c>xdg:schema = org.edgemodders.Key</c>
/// and <c>service = &lt;id&gt;</c>, so a key can also be set with no tool, with libsecret's
/// <c>secret-tool</c>:
/// <code>secret-tool store --label='Edgemodders key: gemini' xdg:schema org.edgemodders.Key service gemini</code>
/// Only the non-variadic libsecret calls (the <c>v</c> ones) are used: .NET cannot call C varargs
/// on Linux. The key text never leaves this process except to the Secret Service, over D-Bus.
/// </summary>
internal static class SecretService
{
    public const string Schema = "org.edgemodders.Key";
    private const string Lib = "libsecret-1.so.0";
    private const string GLib = "libglib-2.0.so.0";
    private const string GObject = "libgobject-2.0.so.0";

    private const int SearchAll = 1 << 1;
    private const int SearchUnlock = 1 << 2;

    [DllImport(Lib)] private static extern int secret_password_storev_sync(IntPtr schema, IntPtr attributes, IntPtr collection, IntPtr label, IntPtr password, IntPtr cancellable, out IntPtr error);
    [DllImport(Lib)] private static extern IntPtr secret_password_lookupv_sync(IntPtr schema, IntPtr attributes, IntPtr cancellable, out IntPtr error);
    [DllImport(Lib)] private static extern int secret_password_clearv_sync(IntPtr schema, IntPtr attributes, IntPtr cancellable, out IntPtr error);
    [DllImport(Lib)] private static extern IntPtr secret_password_searchv_sync(IntPtr schema, IntPtr attributes, int flags, IntPtr cancellable, out IntPtr error);
    [DllImport(Lib)] private static extern void secret_password_free(IntPtr password);
    [DllImport(Lib)] private static extern IntPtr secret_retrievable_get_attributes(IntPtr retrievable);
    [DllImport(Lib)] private static extern ulong secret_retrievable_get_modified(IntPtr retrievable);

    [DllImport(GLib)] private static extern IntPtr g_hash_table_new(IntPtr hash, IntPtr equal);
    [DllImport(GLib)] private static extern int g_hash_table_insert(IntPtr table, IntPtr key, IntPtr value);
    [DllImport(GLib)] private static extern IntPtr g_hash_table_lookup(IntPtr table, IntPtr key);
    [DllImport(GLib)] private static extern void g_hash_table_unref(IntPtr table);
    [DllImport(GLib)] private static extern void g_list_free(IntPtr list);
    [DllImport(GLib)] private static extern void g_error_free(IntPtr error);
    [DllImport(GObject)] private static extern void g_object_unref(IntPtr obj);

    /// <summary>One stored key, as a search sees it: its service and when it was saved.</summary>
    public sealed record Item(string Service, DateTimeOffset Modified);

    private static readonly Lazy<IntPtr> SchemaPtr = new(MakeSchema);
    private static readonly Lazy<(IntPtr Hash, IntPtr Equal)> StrFuncs = new(() =>
    {
        var glib = NativeLibrary.Load(GLib);
        return (NativeLibrary.GetExport(glib, "g_str_hash"), NativeLibrary.GetExport(glib, "g_str_equal"));
    });

    /// <summary>
    /// SecretSchema: a name, flags (none: the name is matched, as the xdg:schema attribute), 32
    /// attributes of { name, type }, then reserved fields. Made once and kept for the process.
    /// </summary>
    private static IntPtr MakeSchema()
    {
        const int size = 8 + 8 + 32 * 16 + 8 + 7 * 8;
        var p = Marshal.AllocHGlobal(size);
        Marshal.Copy(new byte[size], 0, p, size);
        Marshal.WriteIntPtr(p, 0, Marshal.StringToCoTaskMemUTF8(Schema));
        Marshal.WriteInt32(p, 8, 0);
        Marshal.WriteIntPtr(p, 16, Marshal.StringToCoTaskMemUTF8("service"));
        Marshal.WriteInt32(p, 24, 0); // SECRET_SCHEMA_ATTRIBUTE_STRING
        return p;
    }

    /// <summary>Calls libsecret with the attributes given (service, or none), freeing what it made.</summary>
    private static T With<T>(string? service, Func<IntPtr, T> call)
    {
        (IntPtr Hash, IntPtr Equal) f;
        try
        {
            _ = SchemaPtr.Value;
            f = StrFuncs.Value;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            throw Unavailable(e.Message);
        }
        var table = g_hash_table_new(f.Hash, f.Equal);
        var name = Marshal.StringToCoTaskMemUTF8("service");
        var value = service is null ? IntPtr.Zero : Marshal.StringToCoTaskMemUTF8(service);
        try
        {
            if (service is not null)
            {
                g_hash_table_insert(table, name, value);
            }
            return call(table);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            throw Unavailable(e.Message);
        }
        finally
        {
            g_hash_table_unref(table);
            Marshal.FreeCoTaskMem(name);
            if (value != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(value);
            }
        }
    }

    private static InvalidOperationException Unavailable(string why) =>
        new($"The shared key store needs the desktop's Secret Service (GNOME Keyring or KWallet) through libsecret, which did not answer: {why}. Set the environment variable instead");

    private static void Check(IntPtr error)
    {
        if (error == IntPtr.Zero)
        {
            return;
        }
        var message = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(error, 8)) ?? "unknown error";
        g_error_free(error);
        throw Unavailable(message);
    }

    /// <summary>The service's key, or null when none is stored.</summary>
    public static string? Lookup(string service) => With(service, attrs =>
    {
        var p = secret_password_lookupv_sync(SchemaPtr.Value, attrs, IntPtr.Zero, out var error);
        Check(error);
        if (p == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            return Marshal.PtrToStringUTF8(p);
        }
        finally
        {
            secret_password_free(p); // libsecret wipes it
        }
    });

    /// <summary>Saves the key, replacing the service's item if there is one.</summary>
    public static void Store(string service, string label, string key) => With(service, attrs =>
    {
        var l = Marshal.StringToCoTaskMemUTF8(label);
        var k = Marshal.StringToCoTaskMemUTF8(key);
        try
        {
            secret_password_storev_sync(SchemaPtr.Value, attrs, IntPtr.Zero, l, k, IntPtr.Zero, out var error);
            Check(error);
            return 0;
        }
        finally
        {
            Marshal.FreeCoTaskMem(l);
            for (var i = 0; i < key.Length; i++)
            {
                Marshal.WriteByte(k, i, 0);
            }
            Marshal.FreeCoTaskMem(k);
        }
    });

    /// <summary>Removes the service's items. True when there was one.</summary>
    public static bool Clear(string service) => With(service, attrs =>
    {
        var removed = secret_password_clearv_sync(SchemaPtr.Value, attrs, IntPtr.Zero, out var error);
        Check(error);
        return removed != 0;
    });

    /// <summary>The stored keys (one service, or all of ours), without their secrets.</summary>
    public static IReadOnlyList<Item> Search(string? service = null) => With(service, attrs =>
    {
        var list = secret_password_searchv_sync(SchemaPtr.Value, attrs, SearchAll | SearchUnlock, IntPtr.Zero, out var error);
        Check(error);
        var items = new List<Item>();
        var key = Marshal.StringToCoTaskMemUTF8("service");
        try
        {
            // GList: { data, next, prev }.
            for (var node = list; node != IntPtr.Zero; node = Marshal.ReadIntPtr(node, 8))
            {
                var r = Marshal.ReadIntPtr(node, 0);
                var a = secret_retrievable_get_attributes(r);
                var s = Marshal.PtrToStringUTF8(g_hash_table_lookup(a, key));
                g_hash_table_unref(a);
                if (s is not null)
                {
                    items.Add(new Item(s, DateTimeOffset.FromUnixTimeSeconds((long)secret_retrievable_get_modified(r))));
                }
                g_object_unref(r);
            }
        }
        finally
        {
            g_list_free(list);
            Marshal.FreeCoTaskMem(key);
        }
        return items;
    });
}
