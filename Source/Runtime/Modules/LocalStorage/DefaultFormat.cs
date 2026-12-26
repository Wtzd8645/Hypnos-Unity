using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal static class DefaultFormat
    {
        private const int MaxDepth = 10;
        private const byte NullFlag = 0x80;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        // The default format and the consumer's types are used only on the main thread.
        private static readonly Dictionary<Type, Dictionary<string, FieldInfo>> Fields = new Dictionary<Type, Dictionary<string, FieldInfo>>();

        private enum Kind : byte
        {
            Signed = 1,
            Unsigned = 2,
            Boolean = 3,
            Single = 4,
            Double = 5,
            String = 6,
            Sequence = 7,
            Bytes = 8,
            Object = 9
        }

        internal static void Validate(Type type)
        {
            Validate(type, new HashSet<Type>());
        }

        private static void Validate(Type type, HashSet<Type> visited)
        {
            if (!visited.Add(type))
                return;

            switch (GetKind(type))
            {
                case Kind.Sequence:
                    if (type.IsArray && type.GetArrayRank() != 1)
                        throw new NotSupportedException("Only one-dimensional arrays are supported.");
                    Validate(ElementType(type), visited);
                    break;
                case Kind.Object:
                    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                    // Which Unity types are serializable, and their fields, depends on the Unity version.
                    if (type == typeof(object) || IsUnityAssembly(type.Assembly) || !type.IsDefined(typeof(SerializableAttribute), false) || type.IsAbstract ||
                        (!type.IsValueType && type.GetConstructor(Flags, null, Type.EmptyTypes, null) == null))
                        throw new NotSupportedException($"Unsupported storage type: {type}.");
                    foreach (FieldInfo field in GetFields(type).Values)
                        Validate(field.FieldType, visited);
                    break;
            }
        }

        private static bool IsUnityAssembly(Assembly assembly)
        {
            string name = assembly.GetName().Name;
            return name == "UnityEngine" || name.StartsWith("UnityEngine.", StringComparison.Ordinal);
        }

        private static bool IsFrameworkAssembly(Assembly assembly)
        {
            if (assembly == typeof(object).Assembly)
                return true;

            string name = assembly.GetName().Name;
            return name == "System" || name == "netstandard" || name.StartsWith("System.", StringComparison.Ordinal);
        }

        private static Kind GetKind(Type type)
        {
            switch (Type.GetTypeCode(type))
            {
                case TypeCode.SByte:
                case TypeCode.Int16:
                case TypeCode.Int32:
                case TypeCode.Int64:
                    return Kind.Signed;
                case TypeCode.Char:
                case TypeCode.Byte:
                case TypeCode.UInt16:
                case TypeCode.UInt32:
                case TypeCode.UInt64:
                    return Kind.Unsigned;
                case TypeCode.Boolean: return Kind.Boolean;
                case TypeCode.Single: return Kind.Single;
                case TypeCode.Double: return Kind.Double;
                case TypeCode.String: return Kind.String;
            }

            if (type == typeof(byte[]))
                return Kind.Bytes;
            if (type.IsArray || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)))
                return Kind.Sequence;
            return Kind.Object;
        }

        private static Type ElementType(Type type)
        {
            return type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
        }

        private static Dictionary<string, FieldInfo> GetFields(Type type)
        {
            if (Fields.TryGetValue(type, out Dictionary<string, FieldInfo> fields))
                return fields;

            fields = new Dictionary<string, FieldInfo>();
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type current = type; current != typeof(object) && current != typeof(ValueType); current = current.BaseType)
            {
                // Our field selection cannot capture framework base class state, so skipping it would lose data.
                if (IsFrameworkAssembly(current.Assembly))
                    throw new NotSupportedException($"Unsupported storage type: {type}. Framework type {current} cannot be stored by its fields.");
                if (!current.IsDefined(typeof(SerializableAttribute), false))
                    continue;
                foreach (FieldInfo field in current.GetFields(Flags))
                {
                    if (field.IsInitOnly || field.IsNotSerialized)
                        continue;
                    if (!field.IsPublic && !field.IsDefined(typeof(SerializeField), false))
                        continue;
                    if (!fields.TryAdd(field.Name, field))
                        throw new NotSupportedException($"Duplicate storage field: {field.Name}.");
                }
            }
            Fields.Add(type, fields);
            return fields;
        }

        internal static byte[] Serialize<T>(T value)
        {
            using MemoryStream stream = new MemoryStream();
            using BinaryWriter writer = new BinaryWriter(stream);
            WriteValue(writer, typeof(T), value, 1);
            return stream.ToArray();
        }

        private static void WriteValue(BinaryWriter writer, Type type, object value, int depth)
        {
            Kind kind = GetKind(type);
            writer.Write(value == null ? (byte)((byte)kind | NullFlag) : (byte)kind);
            // Empty and null sequences have no elements from which to recover the nested types.
            Type nested = type;
            Kind nestedKind = kind;
            while (nestedKind == Kind.Sequence)
            {
                nested = ElementType(nested);
                nestedKind = GetKind(nested);
                writer.Write((byte)nestedKind);
            }
            if (value == null)
                return;
            if (value.GetType() != type)
                throw new NotSupportedException("Values must match their declared type.");
            if (depth > MaxDepth && (kind == Kind.Object || kind == Kind.Sequence || kind == Kind.Bytes))
                throw new NotSupportedException("At most ten nested objects or collections are supported.");

            switch (kind)
            {
                case Kind.Signed: writer.Write(Convert.ToInt64(value)); break;
                case Kind.Unsigned: writer.Write(Convert.ToUInt64(value)); break;
                case Kind.Boolean: writer.Write((bool)value); break;
                case Kind.Single: writer.Write((float)value); break;
                case Kind.Double: writer.Write((double)value); break;
                case Kind.String: WriteString(writer, (string)value); break;
                case Kind.Bytes:
                    byte[] bytes = (byte[])value;
                    writer.Write(bytes.Length);
                    writer.Write(bytes);
                    break;
                case Kind.Sequence:
                    Type elementType = ElementType(type);
                    IList items = (IList)value;
                    writer.Write(items.Count);
                    foreach (object item in items)
                        WriteValue(writer, elementType, item, depth + 1);
                    break;
                case Kind.Object:
                    Dictionary<string, FieldInfo> fields = GetFields(type);
                    writer.Write(fields.Count);
                    foreach (FieldInfo field in fields.Values)
                    {
                        WriteString(writer, field.Name);
                        WriteValue(writer, field.FieldType, field.GetValue(value), depth + 1);
                    }
                    break;
            }
        }

        private static void WriteString(BinaryWriter writer, string value)
        {
            try
            {
                byte[] bytes = Utf8.GetBytes(value);
                writer.Write(bytes.Length);
                writer.Write(bytes);
            }
            catch (EncoderFallbackException)
            {
                throw new ArgumentException("Strings must contain valid UTF-16.");
            }
        }

        internal static bool TryDeserialize<T>(byte[] bytes, out T value)
        {
            value = default;
            using MemoryStream stream = new MemoryStream(bytes, false);
            using BinaryReader reader = new BinaryReader(stream);
            try
            {
                object result = ReadValue(reader, typeof(T), 1);
                if (result == null || stream.Position != stream.Length)
                    return false;

                value = (T)result;
                return true;
            }
            catch (Exception error) when (error is InvalidDataException || error is EndOfStreamException ||
                                          error is DecoderFallbackException || error is OverflowException)
            {
                return false;
            }
        }

        private static bool Compatible(Kind stored, Kind requested)
        {
            return stored == requested
                || ((stored == Kind.Signed || stored == Kind.Unsigned) && (requested == Kind.Signed || requested == Kind.Unsigned))
                || ((stored == Kind.Sequence || stored == Kind.Bytes) && (requested == Kind.Sequence || requested == Kind.Bytes));
        }

        private static void CheckType(BinaryReader reader, Kind kind, Type type)
        {
            while (true)
            {
                if (type != null && !Compatible(kind, GetKind(type)))
                    throw new InvalidDataException();
                if (kind != Kind.Sequence && kind != Kind.Bytes)
                    return;

                type = type == null ? null : ElementType(type);
                kind = kind == Kind.Bytes ? Kind.Unsigned : (Kind)reader.ReadByte();
            }
        }

        // A null target type consumes a removed field without constructing its original type.
        private static object ReadValue(BinaryReader reader, Type type, int depth)
        {
            byte tag = reader.ReadByte();
            Kind kind = (Kind)(tag & ~NullFlag);
            CheckType(reader, kind, type);
            if ((tag & NullFlag) != 0)
            {
                if (type != null && type.IsValueType)
                    throw new InvalidDataException();
                return null;
            }
            if (depth > MaxDepth && (kind == Kind.Object || kind == Kind.Sequence || kind == Kind.Bytes))
                throw new InvalidDataException();

            switch (kind)
            {
                case Kind.Signed: return ConvertInteger(reader.ReadInt64(), type);
                case Kind.Unsigned: return ConvertInteger(reader.ReadUInt64(), type);
                case Kind.Boolean: return reader.ReadBoolean();
                case Kind.Single: return reader.ReadSingle();
                case Kind.Double: return reader.ReadDouble();
                case Kind.String: return ReadString(reader);
                case Kind.Sequence:
                case Kind.Bytes:
                    return ReadSequence(reader, type, depth, kind == Kind.Bytes);
                case Kind.Object:
                    return ReadObject(reader, type, depth);
                default:
                    throw new InvalidDataException();
            }
        }

        private static object ConvertInteger(object value, Type type)
        {
            if (type == null)
                return null;
            if (type.IsEnum)
                return Enum.ToObject(type, Convert.ChangeType(value, Enum.GetUnderlyingType(type)));
            return Convert.ChangeType(value, type);
        }

        private static object ReadSequence(BinaryReader reader, Type type, int depth, bool isPacked)
        {
            Type elementType = type == null ? null : ElementType(type);
            int count = ReadLength(reader);
            if (isPacked && type == typeof(byte[]))
                return reader.ReadBytes(count);

            IList items = null;
            if (type != null)
                items = type.IsArray ? Array.CreateInstance(elementType, count) : (IList)Activator.CreateInstance(type);
            for (int index = 0; index < count; index++)
            {
                object item = isPacked ? ConvertInteger(reader.ReadByte(), elementType) : ReadValue(reader, elementType, depth + 1);
                if (items is Array array)
                    array.SetValue(item, index);
                else
                    items?.Add(item);
            }
            return items;
        }

        private static object ReadObject(BinaryReader reader, Type type, int depth)
        {
            int count = ReadLength(reader);
            object value = type == null ? null : Activator.CreateInstance(type, true);
            Dictionary<string, FieldInfo> fields = type == null ? null : GetFields(type);
            HashSet<string> names = new HashSet<string>();
            for (int index = 0; index < count; index++)
            {
                string name = ReadString(reader);
                if (!names.Add(name))
                    throw new InvalidDataException();

                FieldInfo field = null;
                fields?.TryGetValue(name, out field);
                object item = ReadValue(reader, field?.FieldType, depth + 1);
                field?.SetValue(value, item);
            }
            return value;
        }

        private static string ReadString(BinaryReader reader)
        {
            return Utf8.GetString(reader.ReadBytes(ReadLength(reader)));
        }

        private static int ReadLength(BinaryReader reader)
        {
            int length = reader.ReadInt32();
            long remaining = reader.BaseStream.Length - reader.BaseStream.Position;
            if (length < 0 || length > remaining)
                throw new InvalidDataException();
            return length;
        }
    }
}