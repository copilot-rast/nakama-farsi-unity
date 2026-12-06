using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Assets;
using Xunit;

namespace UnityEngine.AddressableAssets
{
    [Serializable]
    public class AssetReference
    {
        [SerializeField] private string m_AssetGUID = "";
        [SerializeField] private string m_SubObjectName = "";

        public AssetReference() { }

        public AssetReference(string guid) { m_AssetGUID = guid; }

        public string AssetGUID => m_AssetGUID;

        public string SubObjectName { get => m_SubObjectName; set => m_SubObjectName = value; }
    }

    [Serializable]
    public class AssetReferenceT<TObject> : AssetReference
    {
        public AssetReferenceT(string guid) : base(guid) { }
    }

    [Serializable]
    public class AssetReferenceTexture2D : AssetReferenceT<Texture2D>
    {
        public AssetReferenceTexture2D(string guid) : base(guid) { }
    }

    public sealed class AudioClip { }

    public sealed class Texture2D { }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SerializeFieldAttribute : Attribute { }
}

namespace PolicePatrol.Sdk.Tests
{
    using UnityEngine.AddressableAssets;

    public sealed class AddressableReferenceTests
    {
        private const string Hello = "0123456789abcdef0123456789abcdef";
        private const string Face = "fedcba9876543210fedcba9876543210";
        private const string Fresh = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

        [Serializable]
        private sealed class Line
        {
            [field: SerializeField] public string Text { get; set; } = "";
            [field: SerializeField] public AssetReferenceT<AudioClip> ClipRef { get; set; } = new AssetReferenceT<AudioClip>("");
            [field: SerializeField] public AssetReferenceTexture2D ImageRef { get; set; } = new AssetReferenceTexture2D("");
        }

        private sealed class Card
        {
            public Line[] Lines = Array.Empty<Line>();
            public AssetReference Plain = new AssetReference("");
        }

        private static readonly Dictionary<string, string> Entries = new()
        {
            [Hello] = "Dialogue/Audio/Hello",
            [Face] = "Dialogue/Image/Face",
            [Fresh] = "Dialogue/Audio/Fresh",
        };

        private static AssetJsonOptions Options(AddressableReferenceConverter converter = null)
        {
            var options = new AssetJsonOptions();
            options.Converters.Add(converter ?? Editor());
            return options;
        }

        private static AddressableReferenceConverter Editor() => new()
        {
            AddressOf = guid => Entries.TryGetValue(guid, out var a) ? a : null,
            GuidOf = address => Entries.FirstOrDefault(e => e.Value == address).Key,
        };

        [Fact]
        public void Writes_address_guid_and_type_for_every_asset_reference_kind()
        {
            var card = new Card
            {
                Lines = new[] { new Line { Text = "hi", ClipRef = new AssetReferenceT<AudioClip>(Hello), ImageRef = new AssetReferenceTexture2D(Face) }, new Line() },
                Plain = new AssetReference(Hello),
            };

            var json = AssetObjectJson.Write(card, Options());

            json.ToString(Formatting.None).Should().Be(
                "{\"Lines\":[{\"<Text>k__BackingField\":\"hi\"," +
                "\"<ClipRef>k__BackingField\":{\"address\":\"Dialogue/Audio/Hello\",\"guid\":\"" + Hello + "\",\"type\":\"AudioClip\"}," +
                "\"<ImageRef>k__BackingField\":{\"address\":\"Dialogue/Image/Face\",\"guid\":\"" + Face + "\",\"type\":\"Texture2D\"}}," +
                "{\"<Text>k__BackingField\":\"\",\"<ClipRef>k__BackingField\":null,\"<ImageRef>k__BackingField\":null}]," +
                "\"Plain\":{\"address\":\"Dialogue/Audio/Hello\",\"guid\":\"" + Hello + "\",\"type\":\"\"}}");
        }

        [Fact]
        public void Warns_when_the_file_is_not_addressable_and_still_sends_the_guid()
        {
            var converter = Editor();
            converter.Context = "Assets/Dialogue/Card.asset";
            var json = AssetObjectJson.Write(new Line { ClipRef = new AssetReferenceT<AudioClip>("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb") }, Options(converter));

            json["<ClipRef>k__BackingField"]!["address"]!.Value<string>().Should().BeEmpty();
            json["<ClipRef>k__BackingField"]!["guid"]!.Value<string>().Should().Be("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
            converter.Warnings.Should().ContainSingle().Which.Should().StartWith("Assets/Dialogue/Card.asset: the AudioClip reference bbbbbbbb");
        }

        [Fact]
        public void Applying_sets_the_guid_and_round_trips()
        {
            var source = new Line { Text = "x", ClipRef = new AssetReferenceT<AudioClip>(Hello), ImageRef = new AssetReferenceTexture2D(Face) };
            var json = AssetObjectJson.Write(source, Options());
            var target = new Line();
            var keep = target.ClipRef;

            AssetObjectJson.Apply(json, target, Options()).IsClean.Should().BeTrue();

            target.ClipRef.Should().BeSameAs(keep);
            target.ClipRef.AssetGUID.Should().Be(Hello);
            target.ImageRef.AssetGUID.Should().Be(Face);
            AssetObjectJson.Write(target, Options()).ToString().Should().Be(json.ToString());
        }

        [Fact]
        public void The_address_wins_over_a_missing_or_stale_guid()
        {
            var target = new Line { ClipRef = new AssetReferenceT<AudioClip>(Hello) };
            target.ClipRef.SubObjectName = "old";
            var data = JObject.Parse("{\"<ClipRef>k__BackingField\":{\"address\":\"Dialogue/Audio/Fresh\",\"guid\":\"" + Hello + "\",\"type\":\"AudioClip\"}," +
                "\"<ImageRef>k__BackingField\":{\"address\":\"Dialogue/Image/Face\",\"type\":\"Texture2D\"}}");

            AssetObjectJson.Apply(data, target, Options());

            target.ClipRef.AssetGUID.Should().Be(Fresh);
            target.ClipRef.SubObjectName.Should().BeEmpty();
            target.ImageRef.AssetGUID.Should().Be(Face);
        }

        [Fact]
        public void Old_payloads_null_and_unknown_addresses_are_handled()
        {
            var converter = Editor();
            var target = new Line { ClipRef = new AssetReferenceT<AudioClip>(Hello), ImageRef = new AssetReferenceTexture2D(Face) };
            var data = JObject.Parse("{\"<ClipRef>k__BackingField\":{\"m_AssetGUID\":\"" + Fresh + "\",\"m_SubObjectName\":\"\"},\"<ImageRef>k__BackingField\":null}");

            AssetObjectJson.Apply(data, target, Options(converter));

            target.ClipRef.AssetGUID.Should().Be(Fresh);
            target.ImageRef.AssetGUID.Should().BeEmpty();

            AssetObjectJson.Apply(JObject.Parse("{\"<ClipRef>k__BackingField\":{\"address\":\"Dialogue/Audio/Gone\",\"guid\":\"\"}}"), target, Options(converter));
            target.ClipRef.AssetGUID.Should().BeEmpty();
            converter.Warnings.Should().ContainSingle(w => w.Contains("Dialogue/Audio/Gone"));
        }

        [Fact]
        public void At_runtime_the_guid_is_used_without_lookups()
        {
            var options = new AssetJsonOptions();
            options.Converters.Add(new AddressableReferenceConverter());
            var target = new Line { ClipRef = null };

            AssetObjectJson.Apply(JObject.Parse("{\"<ClipRef>k__BackingField\":{\"address\":\"Dialogue/Audio/Hello\",\"guid\":\"" + Hello.ToUpperInvariant() + "\"}}"), target, options);

            target.ClipRef.Should().NotBeNull();
            target.ClipRef.AssetGUID.Should().Be(Hello);
            AssetObjectJson.Write(target, options)["<ClipRef>k__BackingField"]!["address"]!.Value<string>().Should().BeEmpty();
        }
    }
}
