using System.Reflection;
using System.Text;
// Prints override stubs for every abstract member of TexHelper and ScratchImage, plus the public shape of Image and TexMetadata.
var asm = Assembly.LoadFrom(args[0]);
string T(Type t)
{
    if (t == typeof(void)) return "void";
    if (t.IsByRef) return T(t.GetElementType());
    if (t.IsArray) return T(t.GetElementType()) + "[]";
    if (t.IsGenericType) return t.Namespace + "." + t.Name.Split('`')[0] + "<" + string.Join(", ", t.GetGenericArguments().Select(T)) + ">";
    return (t.Namespace == null ? "" : "global::" + t.Namespace + ".") + t.Name.Replace('+', '.');
}
string P(ParameterInfo p)
{
    var mod = p.IsOut ? "out " : p.ParameterType.IsByRef ? "ref " : "";
    var def = p.HasDefaultValue ? " = " + (p.DefaultValue == null ? "default" : p.DefaultValue is bool b ? (b ? "true" : "false") : p.ParameterType.IsEnum || (p.ParameterType.IsByRef == false && p.DefaultValue.GetType().IsEnum) ? $"({T(p.ParameterType)}){Convert.ToInt64(p.DefaultValue)}" : p.DefaultValue is float f ? f + "f" : p.DefaultValue.ToString()) : "";
    return mod + T(p.ParameterType) + " " + p.Name + def;
}
foreach (var name in new[] { "DirectXTexNet.TexHelper", "DirectXTexNet.ScratchImage" })
{
    var t = asm.GetType(name);
    var sb = new StringBuilder();
    sb.AppendLine($"// ---- {name}");
    foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Where(m => m.IsAbstract))
    {
        var vis = m.IsPublic ? "public" : m.IsFamilyOrAssembly || m.IsFamily ? "protected" : "internal";
        if (m.IsSpecialName && (m.Name.StartsWith("get_") || m.Name.StartsWith("set_")))
        {
            var prop = t.GetProperty(m.Name[4..], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            sb.AppendLine($"    {vis} override {T(prop.PropertyType)} {prop.Name} {{ {(prop.GetMethod?.IsAbstract == true ? "get => throw NS(); " : "")}{(prop.SetMethod?.IsAbstract == true ? "set => throw NS(); " : "")}}}  // PROP");
            continue;
        }
        sb.AppendLine($"    {vis} override {T(m.ReturnType)} {m.Name}({string.Join(", ", m.GetParameters().Select(P))}) => throw NS(\"{m.Name}\");");
    }
    Console.Write(sb.ToString());
}
foreach (var name in new[] { "DirectXTexNet.Image", "DirectXTexNet.TexMetadata", "DirectXTexNet.ScratchImage" })
{
    var t = asm.GetType(name);
    Console.WriteLine($"// ---- shape of {name}: abstract={t.IsAbstract} sealed={t.IsSealed}");
    foreach (var c in t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        Console.WriteLine($"//   ctor {(c.IsPublic ? "public" : c.IsFamily ? "protected" : "other")} ({string.Join(", ", c.GetParameters().Select(P))})");
    foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
        Console.WriteLine($"//   field {T(f.FieldType)} {f.Name}");
    foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => !(p.GetMethod?.IsAbstract ?? false)))
        Console.WriteLine($"//   prop {T(p.PropertyType)} {p.Name}");
    foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsAbstract && !m.IsSpecialName))
        Console.WriteLine($"//   method {T(m.ReturnType)} {m.Name}({string.Join(", ", m.GetParameters().Select(P))}) virtual={m.IsVirtual}");
}
