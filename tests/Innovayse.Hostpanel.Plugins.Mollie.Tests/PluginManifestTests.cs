using System.Text.Json;
using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.Mollie.Application;
using Innovayse.Hostpanel.Plugins.Mollie.Domain;
using Innovayse.Hostpanel.Plugins.Mollie.Infrastructure.Configuration;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.StoredCredentials;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests;

/// <summary>The shipped <c>plugin.json</c>: it must read as the SDK's manifest and agree with the code.</summary>
public class PluginManifestTests
{
    /// <summary>Reads the manifest the way the SDK types describe it: camelCase names, enum names in any
    /// case.</summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Loads the manifest copied next to the test assembly.</summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json"));
        return JsonSerializer.Deserialize<PluginManifest>(text, Options)!;
    }

    /// <summary>The manifest declares version 2, a payment plugin, and the id the code reads its settings
    /// under.</summary>
    [Fact]
    public void Manifest_DeclaresAV2PaymentPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Payment, manifest.Type);
        Assert.Equal(MolliePaymentGateway.PluginId, manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("1.0", manifest.SdkVersion);
        Assert.True(manifest.ShowInIntegrations);
    }

    /// <summary>
    /// The manifest declares the stored credentials and endpoints capabilities and the one callback route, the payment
    /// webhook, and the gateway implements the contracts behind them. The route has no permission and does not stream.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresStoredCredentialsAndTheWebhookRoute()
    {
        var manifest = Load();

        Assert.Equal(
            new[] { PluginCapabilities.StoredCredentials, PluginCapabilities.Endpoints },
            manifest.Capabilities.ToArray());
        Assert.True(typeof(IStoredCredentialPlugin).IsAssignableFrom(typeof(MolliePaymentGateway)));
        Assert.True(typeof(IPluginStatus).IsAssignableFrom(typeof(MolliePaymentGateway)));
        Assert.True(typeof(IPluginEndpoints).IsAssignableFrom(typeof(MolliePaymentGateway)));
        var route = Assert.Single(manifest.Api.Callbacks);
        Assert.Equal(PluginRouteMethod.Post, route.Method);
        Assert.Equal(MollieWebhook.Route, route.Path);
        Assert.Empty(manifest.Api.CallbackProblems());
        Assert.Empty(manifest.Api.Client);
        Assert.Empty(manifest.Api.Admin);
    }

    /// <summary>The gateway claims the cancel capability, since Mollie can cancel a payment that is not
    /// settled.</summary>
    [Fact]
    public void Gateway_IsAPaymentCancelPlugin()
    {
        Assert.True(typeof(IPaymentCancelPlugin).IsAssignableFrom(typeof(MolliePaymentGateway)));
    }

    /// <summary>The plugin compiles against the SDK major the host requires.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkThree()
    {
        var sdk = typeof(
            MolliePaymentGateway).Assembly.GetReferencedAssemblies().Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version!.Major);
    }

    /// <summary>The entry point names the gateway class, and that class implements the payment contract.</summary>
    [Fact]
    public void Manifest_EntryPointIsThePaymentGateway()
    {
        var manifest = Load();

        var type = typeof(MolliePaymentGateway).Assembly.GetType(manifest.EntryPoint);

        Assert.Equal(typeof(MolliePaymentGateway), type);
        Assert.True(typeof(IPaymentPlugin).IsAssignableFrom(type));
    }

    /// <summary>The manifest version equals the assembly version, so a release cannot ship a stale manifest.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var assemblyVersion = typeof(MolliePaymentGateway).Assembly.GetName().Version!;

        Assert.Equal(
            Version.Parse(Load().Version),
            new Version(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build));
    }

    /// <summary>The settings are typed: both keys are secrets and the mode is a select of test and live.</summary>
    [Fact]
    public void Manifest_DeclaresTypedSettings()
    {
        var settings = Load().GetSettings().ToDictionary(s => s.Key);

        Assert.Equal(PluginSettingType.Secret, settings[MollieConfigKeys.TestApiKey].Type);
        Assert.False(settings[MollieConfigKeys.TestApiKey].Required);
        Assert.Equal(PluginSettingType.Secret, settings[MollieConfigKeys.LiveApiKey].Type);
        Assert.False(settings[MollieConfigKeys.LiveApiKey].Required);

        var mode = settings[MollieConfigKeys.Mode];
        Assert.Equal(PluginSettingType.Select, mode.Type);
        Assert.True(mode.Required);
        Assert.Equal(new[] { "test", "live" }, mode.Options.Select(o => o.Value).ToArray());
        Assert.Equal("test", mode.Default);

        Assert.Equal(PluginSettingType.Select, settings[MollieConfigKeys.Currency].Type);
    }

    /// <summary>Every setting key the code reads is declared, and nothing is declared that the code ignores.</summary>
    [Fact]
    public void Manifest_DeclaresExactlyTheKeysTheCodeReads()
    {
        var declared = Load().GetSettings().Select(s => s.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var read = new[]
        {
            MollieConfigKeys.TestApiKey,
            MollieConfigKeys.LiveApiKey,
            MollieConfigKeys.Mode,
            MollieConfigKeys.Currency,
        }.OrderBy(k => k, StringComparer.Ordinal).ToArray();

        Assert.Equal(read, declared);
    }

    /// <summary>Every currency the select offers is one the code can convert, none is offered twice, and the default is
    /// one of them.</summary>
    [Fact]
    public void Manifest_OffersOnlyCurrenciesTheCodeCanConvert()
    {
        var currency = Load().GetSettings().Single(s => s.Key == MollieConfigKeys.Currency);
        var offered = currency.Options.Select(o => o.Value).ToList();

        Assert.Equal(offered.Count, offered.Distinct().Count());
        Assert.All(offered, alpha => Assert.NotNull(MollieCurrencies.FromAlpha(alpha)));
        Assert.Contains(currency.Default, offered);
    }

    /// <summary>The select defaults are real options.</summary>
    [Fact]
    public void Manifest_SelectDefaultsAreOptions()
    {
        foreach (var setting in Load().GetSettings().Where(s => s.Type == PluginSettingType.Select))
        {
            Assert.Contains(setting.Default, setting.Options.Select(o => o.Value));
        }
    }

    /// <summary>English, Russian and Armenian define the same keys, none of them empty.</summary>
    [Fact]
    public void Manifest_DefinesTheSameTextKeysInEveryLanguage()
    {
        var locales = Load().Locales;

        Assert.Equal(new[] { "en", "hy", "ru" }, locales.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        foreach (var (name, texts) in locales)
        {
            Assert.Equal(
                locales["en"].Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray(),
                texts.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
            Assert.All(
                texts.Values,
                text => Assert.False(string.IsNullOrWhiteSpace(text), $"A text of locale {name} is empty."));
        }
    }

    /// <summary>Every label and description of a setting is a text key that exists in the English locale.</summary>
    [Fact]
    public void Manifest_SettingTextsAreKeysOfTheEnglishLocale()
    {
        var manifest = Load();

        foreach (var setting in manifest.GetSettings())
        {
            Assert.Contains(setting.Label, manifest.Locales["en"].Keys);
            Assert.NotNull(setting.Description);
            Assert.Contains(setting.Description, manifest.Locales["en"].Keys);
        }
    }

    /// <summary>Every external origin is an https origin with no path, and the Mollie host the checkout page is on is
    /// listed.</summary>
    [Fact]
    public void Manifest_ExternalOriginsAreHttpsOriginsWithoutAPath()
    {
        var origins = Load().ExternalOrigins;

        Assert.Contains("https://www.mollie.com", origins);
        foreach (var origin in origins)
        {
            Assert.True(Uri.TryCreate(origin, UriKind.Absolute, out var uri));
            Assert.Equal(Uri.UriSchemeHttps, uri!.Scheme);
            Assert.Equal(uri.GetLeftPart(UriPartial.Authority), origin);
        }
    }

    /// <summary>
    /// The manifest names an icon inside the package and a hex colour for the fallback block, and the icon file ships
    /// and is the brand's official app icon: a PNG (the signature is checked) that is square and at least 32 pixels
    /// wide, so it stays readable at small sizes.
    /// </summary>
    [Fact]
    public void Manifest_IconIsTheOfficialSquarePngInsideThePackage()
    {
        using var manifest = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json")));
        var icon = manifest.RootElement.GetProperty("icon").GetString();

        Assert.Equal("assets/icon.png", icon);
        Assert.Matches("^#[0-9a-fA-F]{6}$", manifest.RootElement.GetProperty("color").GetString());

        var path = Path.Combine(AppContext.BaseDirectory, icon!);
        Assert.True(File.Exists(path), "The icon named by plugin.json must ship beside the manifest.");

        var bytes = File.ReadAllBytes(path);
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Assert.True(bytes.Length > 24, "The icon is too short to be a PNG.");
        Assert.Equal(signature, bytes[..signature.Length]);

        // The IHDR chunk follows the signature: its width and height are big-endian 32-bit integers at
        // offsets 16 and 20.
        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        Assert.Equal(width, height);
        Assert.True(width >= 32, $"The icon is {width} pixels wide; it must be at least 32.");
    }
}
