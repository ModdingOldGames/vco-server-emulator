using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using OpenVCO.Bots.Util;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// JSON for the autopilot's settings classes without a JSON package (Unity and netstandard both): public read/write
    /// properties of numbers, bools, strings, enums (by name), nested settings objects and lists of those. Unknown or
    /// mistyped fields are skipped, so a profile written by an older build still loads.
    /// </summary>
    public static class SettingsJson
    {
        public static string Write(object value)
        {
            var sb = new StringBuilder();
            WriteValue(sb, value, 0);
            return sb.ToString();
        }

        public static T Read<T>(string json) where T : new()
        {
            var target = new T();
            Populate(target, json);
            return target;
        }

        public static void Populate(object target, string json)
        {
            if (MiniJson.AsObject(MiniJson.Parse(json)) is { } obj) Fill(target, obj);
        }

        private static IEnumerable<PropertyInfo> Props(Type t)
        {
            foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                if (p.CanRead && p.GetIndexParameters().Length == 0) yield return p;
        }

        private static void WriteValue(StringBuilder sb, object? value, int depth)
        {
            switch (value)
            {
                case null: sb.Append("null"); return;
                case string s: Quote(sb, s); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case Enum e: Quote(sb, e.ToString()); return;
                case int or long or short or byte: sb.Append(System.Convert.ToString(value, CultureInfo.InvariantCulture)); return;
                case float f: sb.Append(f.ToString("R", CultureInfo.InvariantCulture)); return;
                case double d: sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); return;
                case IList list:
                    sb.Append('[');
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        WriteValue(sb, list[i], depth + 1);
                    }
                    sb.Append(']');
                    return;
            }
            sb.Append('{');
            bool first = true;
            foreach (PropertyInfo p in Props(value.GetType()))
            {
                if (!p.CanWrite && !typeof(IList).IsAssignableFrom(p.PropertyType)) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append('\n').Append(' ', 2 * (depth + 1));
                Quote(sb, p.Name);
                sb.Append(": ");
                WriteValue(sb, p.GetValue(value), depth + 1);
            }
            if (!first) sb.Append('\n').Append(' ', 2 * depth);
            sb.Append('}');
        }

        private static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char ch in s)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(ch);
                        break;
                }
            }
            sb.Append('"');
        }

        private static void Fill(object target, Dictionary<string, object?> obj)
        {
            foreach (PropertyInfo p in Props(target.GetType()))
            {
                if (!obj.TryGetValue(p.Name, out object? raw)) continue;
                try
                {
                    Type t = p.PropertyType;
                    if (typeof(IList).IsAssignableFrom(t) && t.IsGenericType)
                    {
                        var list = (IList?)p.GetValue(target);
                        if (list == null)
                        {
                            if (!p.CanWrite) continue;
                            list = (IList)Activator.CreateInstance(t)!;
                            p.SetValue(target, list);
                        }
                        list.Clear();
                        Type item = t.GetGenericArguments()[0];
                        foreach (object? element in MiniJson.AsList(raw))
                        {
                            object? converted = Convert(element, item);
                            if (converted != null) list.Add(converted);
                        }
                        continue;
                    }
                    if (!p.CanWrite) continue;
                    object? value = Convert(raw, t);
                    if (value != null || !t.IsValueType) p.SetValue(target, value);
                }
                catch (Exception)
                {
                    // a mistyped field keeps its default
                }
            }
        }

        private static object? Convert(object? raw, Type t)
        {
            if (raw == null) return null;
            if (t == typeof(string)) return raw as string ?? System.Convert.ToString(raw, CultureInfo.InvariantCulture);
            if (t == typeof(bool)) return raw is bool b ? b : (object?)null;
            if (t.IsEnum) return raw is string s && Enum.IsDefined(t, s) ? Enum.Parse(t, s) : (object?)null;
            if (t == typeof(int)) return raw is double d1 ? (int)Math.Round(d1) : (object?)null;
            if (t == typeof(long)) return raw is double d2 ? (long)Math.Round(d2) : (object?)null;
            if (t == typeof(float)) return raw is double d3 ? (float)d3 : (object?)null;
            if (t == typeof(double)) return raw is double d4 ? d4 : (object?)null;
            if (raw is Dictionary<string, object?> obj && t.IsClass && t.GetConstructor(Type.EmptyTypes) != null)
            {
                object instance = Activator.CreateInstance(t)!;
                Fill(instance, obj);
                return instance;
            }
            return null;
        }
    }
}
