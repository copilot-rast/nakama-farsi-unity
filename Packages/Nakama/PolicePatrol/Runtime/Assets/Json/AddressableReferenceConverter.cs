using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;

namespace PolicePatrol.Sdk.Assets
{
    public sealed class AddressableReferenceConverter : IAssetValueConverter
    {
        public const string AddressKey = "address";
        public const string GuidKey = "guid";
        public const string TypeKey = "type";
        public const string LegacyGuidKey = "m_AssetGUID";

        private const string ReferenceTypeName = "UnityEngine.AddressableAssets.AssetReference";
        private const string GenericTypeName = "UnityEngine.AddressableAssets.AssetReferenceT`1";
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public Func<string, string> AddressOf { get; set; }

        public Func<string, string> GuidOf { get; set; }

        public string Context { get; set; }

        public List<string> Warnings { get; } = new List<string>();

        public static bool IsAssetReference(Type type)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                if (current.FullName == ReferenceTypeName)
                {
                    return true;
                }
            }

            return false;
        }

        public static string AssetTypeOf(Type type)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                if (current.IsGenericType && current.GetGenericTypeDefinition().FullName == GenericTypeName)
                {
                    return current.GetGenericArguments()[0].Name;
                }
            }

            return string.Empty;
        }

        public static string GuidOfReference(object reference) =>
            reference == null ? string.Empty : (Field(reference.GetType(), "m_AssetGUID")?.GetValue(reference) as string ?? string.Empty);

        public bool CanConvert(Type type) => IsAssetReference(type);

        public JToken Write(object value)
        {
            var guid = GuidOfReference(value);
            if (string.IsNullOrEmpty(guid))
            {
                return JValue.CreateNull();
            }

            string address = null;
            if (AddressOf != null)
            {
                address = AddressOf(guid);
                if (string.IsNullOrEmpty(address))
                {
                    Warn("the " + Describe(value.GetType()) + " " + guid + " is not Addressable, so the panel cannot show or play it. Put the file in an Addressables group (for dialogues: the Dialogue group).");
                }
            }

            return new JObject
            {
                [AddressKey] = address ?? string.Empty,
                [GuidKey] = guid,
                [TypeKey] = AssetTypeOf(value.GetType()),
            };
        }

        public object Read(JToken token, Type type, object current)
        {
            if (token == null || token.Type == JTokenType.Null)
            {
                return Assign(current, type, string.Empty);
            }

            if (!(token is JObject json))
            {
                return current;
            }

            var guid = (Text(json, GuidKey) ?? Text(json, LegacyGuidKey) ?? string.Empty).Trim().ToLowerInvariant();
            var address = (Text(json, AddressKey) ?? string.Empty).Trim();
            if (address.Length > 0 && GuidOf != null)
            {
                var byAddress = GuidOf(address);
                if (!string.IsNullOrEmpty(byAddress))
                {
                    guid = byAddress;
                }
                else if (guid.Length == 0 || (AddressOf != null && string.IsNullOrEmpty(AddressOf(guid))))
                {
                    Warn("no Addressables entry has the address " + address + "; the reference keeps the GUID " + (guid.Length == 0 ? "(none)" : guid) + ".");
                }
            }

            return Assign(current, type, guid);
        }

        private void Warn(string message) => Warnings.Add(string.IsNullOrEmpty(Context) ? message : Context + ": " + message);

        private static string Describe(Type type)
        {
            var asset = AssetTypeOf(type);
            return asset.Length > 0 ? asset + " reference" : "Addressables reference";
        }

        private static string Text(JObject json, string name) =>
            json[name] is JValue raw && raw.Type == JTokenType.String ? (string)raw : null;

        private static object Assign(object current, Type type, string guid)
        {
            var target = current ?? Create(type, guid);
            if (target == null)
            {
                return null;
            }

            var guidField = Field(target.GetType(), "m_AssetGUID");
            if (guidField == null)
            {
                return target;
            }

            var before = guidField.GetValue(target) as string ?? string.Empty;
            if (!string.Equals(before, guid, StringComparison.OrdinalIgnoreCase))
            {
                guidField.SetValue(target, guid);
                foreach (var name in new[] { "m_SubObjectName", "m_SubObjectType", "m_SubObjectGUID" })
                {
                    var sub = Field(target.GetType(), name);
                    if (sub != null && sub.FieldType == typeof(string))
                    {
                        sub.SetValue(target, string.Empty);
                    }
                }
            }

            return target;
        }

        private static object Create(Type type, string guid)
        {
            if (type.IsAbstract)
            {
                return null;
            }

            var withGuid = type.GetConstructor(new[] { typeof(string) });
            if (withGuid != null)
            {
                return withGuid.Invoke(new object[] { guid });
            }

            return type.GetConstructor(Type.EmptyTypes) != null ? Activator.CreateInstance(type, true) : RuntimeHelpers.GetUninitializedObject(type);
        }

        private static FieldInfo Field(Type type, string name)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                var field = current.GetField(name, Instance | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    return field;
                }
            }

            return null;
        }
    }
}
