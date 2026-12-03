using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace RFThingsCompat.Scripts.Compat;

/// <summary>
/// 「尖塔：琐事」的实现程序集是运行时从内嵌资源加载的（程序集名叫 STS2_Things），
/// 所以这里全部走反射：按程序集名 + 类型全名定位，不硬引用。
/// </summary>
internal static class Things
{
    public const string AssemblyName = "STS2_Things";

    private static Assembly? _assembly;
    private static readonly Dictionary<string, Type?> TypeCache = new(StringComparer.Ordinal);

    public static Assembly? Assembly
    {
        get
        {
            if (_assembly != null)
            {
                return _assembly;
            }
            _assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, AssemblyName, StringComparison.Ordinal));
            return _assembly;
        }
    }

    public static Type? FindType(string fullName)
    {
        if (TypeCache.TryGetValue(fullName, out var cached))
        {
            return cached;
        }

        Type? found = null;
        var assembly = Assembly;
        if (assembly != null)
        {
            found = assembly.GetType(fullName, throwOnError: false);
        }
        if (found == null)
        {
            found = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType(fullName, throwOnError: false))
                .FirstOrDefault(t => t != null);
        }

        TypeCache[fullName] = found;
        return found;
    }
}

/// <summary>反射取值/调用的小工具：字段先从声明类型往上找，方法支持私有实例方法。</summary>
internal static class Reflect
{
    private const BindingFlags InstanceFlags =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static object? GetField(object? instance, string name)
    {
        if (instance == null)
        {
            return null;
        }
        var field = FindField(instance.GetType(), name);
        return field?.GetValue(instance);
    }

    public static T? GetField<T>(object? instance, string name)
    {
        var value = GetField(instance, name);
        return value is T typed ? typed : default;
    }

    /// <summary>按名字取成员：先找属性、再找字段（尖塔琐事的节点字段大量是 { get; init; } 属性）。</summary>
    public static object? GetMember(object? instance, string name)
    {
        if (instance == null)
        {
            return null;
        }
        var property = FindProperty(instance.GetType(), name);
        if (property != null)
        {
            return property.GetValue(instance);
        }
        return FindField(instance.GetType(), name)?.GetValue(instance);
    }

    public static T? GetMember<T>(object? instance, string name)
    {
        var value = GetMember(instance, name);
        return value is T typed ? typed : default;
    }

    /// <summary>按名字写成员：优先属性、再字段。</summary>
    public static void SetMember(object? instance, string name, object? value)
    {
        if (instance == null)
        {
            return;
        }
        var property = FindProperty(instance.GetType(), name);
        if (property != null && property.CanWrite)
        {
            property.SetValue(instance, value);
            return;
        }
        FindField(instance.GetType(), name)?.SetValue(instance, value);
    }


    public static object? GetProperty(object? instance, string name)
    {
        if (instance == null)
        {
            return null;
        }
        var property = FindProperty(instance.GetType(), name);
        return property?.GetValue(instance);
    }

    public static T? GetProperty<T>(object? instance, string name)
    {
        var value = GetProperty(instance, name);
        return value is T typed ? typed : default;
    }

    public static object? Call(object? instance, string name, params object?[]? args)
    {
        if (instance == null)
        {
            return null;
        }
        var method = FindMethod(instance.GetType(), name, args?.Length ?? 0);
        return method?.Invoke(instance, args);
    }

    public static T? Call<T>(object? instance, string name, params object?[]? args)
    {
        var value = Call(instance, name, args);
        return value is T typed ? typed : default;
    }


    // ---- 静态成员 ----
    public static object? GetStatic(Type? type, string name)
    {
        if (type == null)
        {
            return null;
        }
        var field = FindStaticMember(type, name);
        if (field != null)
        {
            return field.GetValue(null);
        }
        const BindingFlags staticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var property = type.GetProperty(name, staticFlags);
        return property?.GetValue(null);
    }

    public static T? GetStatic<T>(Type? type, string name)
    {
        var value = GetStatic(type, name);
        return value is T typed ? typed : default;
    }

    public static object? CallStatic(Type? type, string name, params object?[]? args)
    {
        if (type == null)
        {
            return null;
        }
        var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var method = type.GetMethods(flags)
            .FirstOrDefault(m => m.Name == name && m.GetParameters().Length == (args?.Length ?? 0));
        return method?.Invoke(null, args);
    }

    public static T? CallStatic<T>(Type? type, string name, params object?[]? args)
    {
        var value = CallStatic(type, name, args);
        return value is T typed ? typed : default;
    }

    private static FieldInfo? FindStaticMember(Type type, string name)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        for (var current = type; current != null; current = current.BaseType)
        {
            var field = current.GetField(name, flags | BindingFlags.DeclaredOnly);
            if (field != null)
            {
                return field;
            }
        }
        return type.GetField(name, flags);
    }

    private static FieldInfo? FindField(Type type, string name)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            var field = current.GetField(name, InstanceFlags | BindingFlags.DeclaredOnly);
            if (field != null)
            {
                return field;
            }
        }
        return type.GetField(name, InstanceFlags);
    }

    private static PropertyInfo? FindProperty(Type type, string name)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            var property = current.GetProperty(name, InstanceFlags | BindingFlags.DeclaredOnly);
            if (property != null)
            {
                return property;
            }
        }
        return type.GetProperty(name, InstanceFlags);
    }

    private static MethodInfo? FindMethod(Type type, string name, int argCount)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            var method = current
                .GetMethods(InstanceFlags | BindingFlags.DeclaredOnly)
                .FirstOrDefault(m => m.Name == name && m.GetParameters().Length == argCount);
            if (method != null)
            {
                return method;
            }
        }
        return type.GetMethods(InstanceFlags).FirstOrDefault(m => m.Name == name && m.GetParameters().Length == argCount);
    }
}