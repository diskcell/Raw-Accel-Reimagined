using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using Newtonsoft.Json;
using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class UpdateServiceTests
    {
        internal static void Run()
        {
            Test.Run("IsTrustedDownloadUrl accepts release downloads of this repository on github.com", delegate
            {
                Check.True(UpdateService.IsTrustedDownloadUrl("https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.8.5/Raw-Accel-Reimagined-Windows-x64.zip"), "package");
                Check.True(UpdateService.IsTrustedDownloadUrl("https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.8.5/Raw-Accel-Reimagined-Windows-x64.zip.sha256"), "checksum");
                Check.True(UpdateService.IsTrustedDownloadUrl("https://GITHUB.COM/diskcell/raw-accel-reimagined/releases/download/v1.8.5/file.zip"), "host and path are case-insensitive");
            });

            Test.Run("IsTrustedDownloadUrl accepts the official GitHub release asset hosts", delegate
            {
                Check.True(UpdateService.IsTrustedDownloadUrl("https://release-assets.githubusercontent.com/github-production-release-asset/123/456?sp=r&sig=abc"), "release-assets.githubusercontent.com");
                Check.True(UpdateService.IsTrustedDownloadUrl("https://objects.githubusercontent.com/github-production-release-asset/123/456"), "objects.githubusercontent.com");
                Check.True(UpdateService.IsTrustedDownloadUrl("https://github-releases.githubusercontent.com/123/456"), "github-releases.githubusercontent.com");
            });

            Test.Run("IsTrustedDownloadUrl rejects non-https URLs", delegate
            {
                Check.False(UpdateService.IsTrustedDownloadUrl("http://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.8.5/file.zip"), "http github.com");
                Check.False(UpdateService.IsTrustedDownloadUrl("http://release-assets.githubusercontent.com/x"), "http asset host");
                Check.False(UpdateService.IsTrustedDownloadUrl("ftp://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.8.5/file.zip"), "ftp");
            });

            Test.Run("IsTrustedDownloadUrl rejects github.com paths outside the release download prefix", delegate
            {
                Check.False(UpdateService.IsTrustedDownloadUrl("https://github.com/other/repo/releases/download/v1.0/file.zip"), "other repository");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://github.com/diskcell/Raw-Accel-Reimagined/releases"), "releases page");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://github.com/diskcell/Raw-Accel-Reimagined/archive/refs/heads/main.zip"), "source archive");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://www.github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.8.5/file.zip"), "www.github.com is not allowlisted");
            });

            Test.Run("IsTrustedDownloadUrl rejects lookalike hosts and userinfo tricks", delegate
            {
                Check.False(UpdateService.IsTrustedDownloadUrl("https://github.com.evil.example/diskcell/Raw-Accel-Reimagined/releases/download/v1/file.zip"), "suffix lookalike");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://evil.example/github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1/file.zip"), "path lookalike");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://github.com@evil.example/diskcell/Raw-Accel-Reimagined/releases/download/v1/file.zip"), "userinfo lookalike");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://user@github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1/file.zip"), "userinfo on github.com");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://objects.githubusercontent.com.evil.example/x"), "asset host suffix lookalike");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://evil.example/?u=https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1/file.zip"), "github URL in query string");
            });

            Test.Run("IsTrustedDownloadUrl rejects non-default ports", delegate
            {
                Check.False(UpdateService.IsTrustedDownloadUrl("https://github.com:8443/diskcell/Raw-Accel-Reimagined/releases/download/v1/file.zip"), "github.com custom port");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://release-assets.githubusercontent.com:444/x"), "asset host custom port");
                Check.True(UpdateService.IsTrustedDownloadUrl("https://github.com:443/diskcell/Raw-Accel-Reimagined/releases/download/v1/file.zip"), "explicit default port is allowed");
            });

            Test.Run("IsTrustedDownloadUrl rejects empty, relative and malformed URLs", delegate
            {
                Check.False(UpdateService.IsTrustedDownloadUrl(null), "null");
                Check.False(UpdateService.IsTrustedDownloadUrl(""), "empty");
                Check.False(UpdateService.IsTrustedDownloadUrl("   "), "whitespace");
                Check.False(UpdateService.IsTrustedDownloadUrl("not a url"), "plain text");
                Check.False(UpdateService.IsTrustedDownloadUrl("/diskcell/Raw-Accel-Reimagined/releases/download/v1/file.zip"), "relative path");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://"), "scheme without host");
                Check.False(UpdateService.IsTrustedDownloadUrl("https://github.com:notaport/diskcell/Raw-Accel-Reimagined/releases/download/v1/file.zip"), "invalid port");
            });

            Test.Run("TryParseVersion parses tags with prefixes, prefixes in any case, suffixes and missing components", delegate
            {
                Check.Equal("1.8.5.0", ((Version)InvokePrivate("TryParseVersion", "v1.8.5")[1]).ToString(), "v1.8.5");
                Check.Equal("1.8.5.0", ((Version)InvokePrivate("TryParseVersion", "1.8.5")[1]).ToString(), "1.8.5");
                Check.Equal("1.8.5.0", ((Version)InvokePrivate("TryParseVersion", "V1.8.5")[1]).ToString(), "V1.8.5");
                Check.Equal("1.9.0.0", ((Version)InvokePrivate("TryParseVersion", "  v1.9.0  ")[1]).ToString(), "surrounding whitespace");
                Check.Equal("2.0.0.0", ((Version)InvokePrivate("TryParseVersion", "v2.0")[1]).ToString(), "missing build component");
                Check.Equal("1.2.3.0", ((Version)InvokePrivate("TryParseVersion", "v1.2.3-beta.1")[1]).ToString(), "prerelease suffix");
                Check.Equal("1.2.3.0", ((Version)InvokePrivate("TryParseVersion", "1.2.3+build.7")[1]).ToString(), "build metadata suffix");
                Check.Equal("1.2.3.4", ((Version)InvokePrivate("TryParseVersion", "v1.2.3.4")[1]).ToString(), "four components");
            });

            Test.Run("TryParseVersion rejects malformed tags", delegate
            {
                string[] invalid = { null, "", "   ", "latest", "v", "1", "1.2.x", "1.2.3.4.5", "v1..2" };
                foreach (string tag in invalid)
                {
                    Check.False((bool)InvokePrivate("TryParseVersion", tag)[0], "rejected tag <" + (tag ?? "null") + ">");
                }
            });

            Test.Run("ParseChecksum normalizes a 64-character hex hash and ignores the trailing file name", delegate
            {
                string lower = new string('a', 64);
                Check.Equal(new string('A', 64), (string)InvokePrivate("ParseChecksum", lower)[0], "lowercase hash");
                Check.Equal(new string('A', 64), (string)InvokePrivate("ParseChecksum", lower + "  Raw-Accel-Reimagined-Windows-x64.zip")[0], "hash followed by file name");
                Check.Equal(new string('A', 64), (string)InvokePrivate("ParseChecksum", lower + "\r\n")[0], "hash followed by newline");
                string mixed = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789ABCDEF";
                Check.Equal(mixed.ToUpperInvariant(), (string)InvokePrivate("ParseChecksum", mixed)[0], "mixed hex digits");
            });

            Test.Run("ParseChecksum rejects empty, short, long and non-hex content", delegate
            {
                string[] invalid =
                {
                    null, "", "   ",
                    new string('a', 63),
                    new string('a', 65),
                    new string('g', 64),
                    " " + new string('a', 64)
                };
                foreach (string text in invalid)
                {
                    // Reflection wraps exceptions thrown by the production helper in TargetInvocationException.
                    TargetInvocationException wrapped = Check.Throws<TargetInvocationException>(delegate { InvokePrivate("ParseChecksum", text); }, "invalid checksum <" + (text ?? "null") + ">");
                    Check.True(wrapped.InnerException is InvalidDataException,
                        "invalid checksum <" + (text ?? "null") + "> should throw InvalidDataException, got " + (wrapped.InnerException == null ? "null" : wrapped.InnerException.GetType().Name));
                }
            });

            Test.Run("IsRedirectStatus only accepts HTTP redirect codes", delegate
            {
                int[] redirects = { 301, 302, 303, 307, 308 };
                int[] others = { 200, 204, 300, 304, 400, 404, 500 };
                foreach (int code in redirects) Check.True((bool)InvokePrivate("IsRedirectStatus", (HttpStatusCode)code)[0], "redirect " + code);
                foreach (int code in others) Check.False((bool)InvokePrivate("IsRedirectStatus", (HttpStatusCode)code)[0], "not a redirect " + code);
            });

            Test.Run("ParseFallbackReleaseNotes builds UpdateInfo and allowlisted download URLs from release-notes.json", delegate
            {
                string json = "{\"version\":\"1.8.6\",\"releaseUrl\":\"https://github.com/diskcell/Raw-Accel-Reimagined/releases/tag/v1.8.6\",\"notes\":{\"en\":[\"First change.\",\"Second change.\"],\"pt-BR\":[\"Primeira mudanca.\",\"Segunda mudanca.\"]}}";
                UpdateInfo info = UpdateService.ParseFallbackReleaseNotes(json);
                Check.Equal("1.8.6.0", info.Version.ToString(), "version");
                Check.Equal("v1.8.6", info.TagName, "tag");
                Check.Equal("Raw Accel Reimagined 1.8.6", info.ReleaseName, "release name");
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.8.6/Raw-Accel-Reimagined-Windows-x64.zip", info.PackageUrl, "package url");
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.8.6/Raw-Accel-Reimagined-Windows-x64.zip.sha256", info.ChecksumUrl, "checksum url");
                Check.True(UpdateService.IsTrustedDownloadUrl(info.PackageUrl), "package url passes the download allowlist");
                Check.True(UpdateService.IsTrustedDownloadUrl(info.ChecksumUrl), "checksum url passes the download allowlist");
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/tag/v1.8.6", info.ReleaseUrl, "release url from json");
                Check.Equal(0L, info.PackageSize, "package size unknown");
                Check.Equal("- First change.\n- Second change.\n\n- Primeira mudanca.\n- Segunda mudanca.", info.ReleaseNotes, "release notes");
            });

            Test.Run("ParseFallbackReleaseNotes normalizes the version and replaces an untrusted release URL", delegate
            {
                string json = "{\"version\":\"v2.1.0\",\"releaseUrl\":\"https://evil.example/releases/tag/v2.1.0\",\"notes\":{\"en\":[\"Only English.\"]}}";
                UpdateInfo info = UpdateService.ParseFallbackReleaseNotes(json);
                Check.Equal("2.1.0.0", info.Version.ToString(), "version");
                Check.Equal("v2.1.0", info.TagName, "tag");
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v2.1.0/Raw-Accel-Reimagined-Windows-x64.zip", info.PackageUrl, "package url");
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v2.1.0/Raw-Accel-Reimagined-Windows-x64.zip.sha256", info.ChecksumUrl, "checksum url");
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/tag/v2.1.0", info.ReleaseUrl, "untrusted releaseUrl replaced by the default release page");
                Check.Equal("- Only English.", info.ReleaseNotes, "english-only notes without a trailing blank line");

                UpdateInfo minimal = UpdateService.ParseFallbackReleaseNotes("{\"version\":\"1.9.0\"}");
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.9.0/Raw-Accel-Reimagined-Windows-x64.zip", minimal.PackageUrl, "package url without notes");
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/tag/v1.9.0", minimal.ReleaseUrl, "default release url when releaseUrl is missing");
                Check.Equal("", minimal.ReleaseNotes, "empty notes when notes is missing");
                Check.Equal("v1.9.0", minimal.TagName, "tag without notes");
            });

            Test.Run("ParseFallbackReleaseNotes rejects missing or invalid versions and malformed content", delegate
            {
                Check.Throws<InvalidDataException>(delegate { UpdateService.ParseFallbackReleaseNotes(null); }, "null");
                Check.Throws<InvalidDataException>(delegate { UpdateService.ParseFallbackReleaseNotes(""); }, "empty");
                Check.Throws<InvalidDataException>(delegate { UpdateService.ParseFallbackReleaseNotes("{}"); }, "missing version");
                Check.Throws<InvalidDataException>(delegate { UpdateService.ParseFallbackReleaseNotes("{\"version\":\"latest\"}"); }, "invalid version");
                Check.Throws<JsonReaderException>(delegate { UpdateService.ParseFallbackReleaseNotes("{ broken"); }, "malformed JSON");
            });

            Test.Run("Fallback release-notes URL is fixed to this repository and allowlisted", delegate
            {
                Check.Equal("https://raw.githubusercontent.com/diskcell/Raw-Accel-Reimagined/main/release-notes.json", UpdateService.FallbackReleaseNotesUrl, "fallback url");
                Check.True(UpdateService.IsTrustedReleaseNotesUrl(UpdateService.FallbackReleaseNotesUrl), "fallback url trusted");
                Check.True(UpdateService.IsTrustedReleaseNotesUrl("https://RAW.GITHUBUSERCONTENT.COM/diskcell/raw-accel-reimagined/main/release-notes.json"), "host and path are case-insensitive");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl("http://raw.githubusercontent.com/diskcell/Raw-Accel-Reimagined/main/release-notes.json"), "http");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl("https://raw.githubusercontent.com/other/repo/main/release-notes.json"), "other repository");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl("https://raw.githubusercontent.com/diskcell/Raw-Accel-Reimagined/main/other.json"), "other file");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl("https://raw.githubusercontent.com/diskcell/Raw-Accel-Reimagined/dev/release-notes.json"), "other branch");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl("https://raw.githubusercontent.com.evil.example/diskcell/Raw-Accel-Reimagined/main/release-notes.json"), "lookalike host");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl("https://evil.example/raw.githubusercontent.com/diskcell/Raw-Accel-Reimagined/main/release-notes.json"), "path lookalike");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl("https://raw.githubusercontent.com:8443/diskcell/Raw-Accel-Reimagined/main/release-notes.json"), "custom port");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl("https://user@raw.githubusercontent.com/diskcell/Raw-Accel-Reimagined/main/release-notes.json"), "userinfo");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl(null), "null");
                Check.False(UpdateService.IsTrustedReleaseNotesUrl(""), "empty");
            });

            Test.Run("BuildReleaseDownloadUrl and IsRateLimitStatus cover the fallback contract", delegate
            {
                string packageUrl = UpdateService.BuildReleaseDownloadUrl("1.8.6", UpdateService.PackageAssetName);
                string checksumUrl = UpdateService.BuildReleaseDownloadUrl("1.8.6", UpdateService.ChecksumAssetName);
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.8.6/Raw-Accel-Reimagined-Windows-x64.zip", packageUrl, "package url");
                Check.Equal("https://github.com/diskcell/Raw-Accel-Reimagined/releases/download/v1.8.6/Raw-Accel-Reimagined-Windows-x64.zip.sha256", checksumUrl, "checksum url");
                Check.True(UpdateService.IsTrustedDownloadUrl(packageUrl), "generated package url is allowlisted");
                Check.True(UpdateService.IsTrustedDownloadUrl(checksumUrl), "generated checksum url is allowlisted");
                Check.True(UpdateService.IsRateLimitStatus(HttpStatusCode.Forbidden), "403 triggers the fallback");
                Check.True(UpdateService.IsRateLimitStatus((HttpStatusCode)429), "429 triggers the fallback");
                Check.False(UpdateService.IsRateLimitStatus(HttpStatusCode.NotFound), "404 does not trigger the fallback");
                Check.False(UpdateService.IsRateLimitStatus(HttpStatusCode.Unauthorized), "401 does not trigger the fallback");
                Check.False(UpdateService.IsRateLimitStatus(HttpStatusCode.InternalServerError), "500 does not trigger the fallback");
                Check.False(UpdateService.IsRateLimitStatus(HttpStatusCode.NotModified), "304 is not a rate limit status");
            });

            Test.Run("FormatVersion formats major.minor.build", delegate
            {
                Check.Equal("1.8.5", UpdateService.FormatVersion(new Version(1, 8, 5, 0)), "1.8.5.0");
                Check.Equal("1.2.3", UpdateService.FormatVersion(new Version(1, 2, 3, 99)), "revision ignored");
                Check.Equal("2.0.0", UpdateService.FormatVersion(new Version(2, 0)), "missing build");
                Check.Equal("0.0.0", UpdateService.FormatVersion(null), "null");
            });

            Test.Run("MaximumPackageBytes is 200 MB", delegate
            {
                Check.Equal(200L * 1024 * 1024, UpdateService.MaximumPackageBytes, "limit");
            });
        }

        // Calls a private static helper of UpdateService with a single input argument.
        // Returns [returnValue, outParameter1, outParameter2, ...].
        private static object[] InvokePrivate(string name, object argument)
        {
            MethodInfo method = typeof(UpdateService).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null) throw new Exception("UpdateService." + name + " was not found");
            ParameterInfo[] parameters = method.GetParameters();
            object[] args = new object[parameters.Length];
            args[0] = argument;
            object result = method.Invoke(null, args);
            List<object> values = new List<object>();
            values.Add(result);
            for (int i = 1; i < args.Length; i++) values.Add(args[i]);
            return values.ToArray();
        }
    }
}
