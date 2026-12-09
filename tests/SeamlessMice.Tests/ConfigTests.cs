using System;
using System.Globalization;
using System.IO;
using Xunit;

namespace SeamlessMice.Tests
{
    public class ConfigTests : IDisposable
    {
        private const string ScreenId = "MONITOR\\Acer/with=unicode-\u00f1";
        private readonly string path = Path.Combine(Path.GetTempPath(), "seamless-mice-check-" + Guid.NewGuid().ToString("N") + ".ini");

        public void Dispose()
        {
            GC.SuppressFinalize(this);
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }

        private Configuration SaveExample()
        {
            var config = new Configuration { Enabled = true, PauseFullscreen = false };
            config.Screens[ScreenId] = new Calibration { WidthMm = 344.65, HeightMm = 215.4, TopMm = -39.3, LeftMm = -120.5 };
            config.Save(path);
            return config;
        }

        [Fact]
        public void FirstRunIsDisabledUntilCalibration()
        {
            Assert.False(Configuration.Read(path).Enabled);
        }

        [Fact]
        public void RoundTripPreservesValuesUnderCommaDecimalCulture()
        {
            Configuration config = new Configuration { Enabled = true, PauseFullscreen = false };
            config.Screens[ScreenId] = new Calibration { WidthMm = 344.65, HeightMm = 215.4, TopMm = -39.3, LeftMm = -120.5 };
            CultureInfo original = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
                config.Save(path);
                Configuration read = Configuration.Read(path);
                Assert.True(read.Enabled);
                Assert.False(read.PauseFullscreen);
                Assert.Equal(344.65, read.Screens[ScreenId].WidthMm);
                Assert.Equal(-120.5, read.Screens[ScreenId].LeftMm);
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = original; }
        }

        [Fact]
        public void ReplacementPreservesPreviousConfigurationAsBackup()
        {
            Configuration config = SaveExample();
            config.Save(path);
            Assert.True(File.Exists(path + ".bak"));
        }

        [Fact]
        public void NonFiniteValuesAreRejected()
        {
            SaveExample();
            File.WriteAllText(path, File.ReadAllText(path).Replace("344.65", "NaN"));
            Assert.Throws<FormatException>(delegate { Configuration.Read(path); });
        }

        [Fact]
        public void MalformedBooleanIsRejected()
        {
            File.WriteAllText(path, "enabled=maybe");
            Assert.Throws<FormatException>(delegate { Configuration.Read(path); });
        }

        [Fact]
        public void FutureSchemaVersionIsRejected()
        {
            File.WriteAllText(path, "version=99");
            Assert.Throws<FormatException>(delegate { Configuration.Read(path); });
        }

        [Fact]
        public void DuplicateScreenIdentitiesAreRejected()
        {
            SaveExample();
            string good = File.ReadAllText(path);
            File.WriteAllText(path, good + good.Substring(good.IndexOf("[screen:", StringComparison.Ordinal)));
            Assert.Throws<FormatException>(delegate { Configuration.Read(path); });
        }

        [Fact]
        public void UnknownHotPluggedDisplayRequiresCalibration()
        {
            var missing = new Configuration();
            Assert.Throws<InvalidOperationException>(delegate { missing.MakeLayout(new[] { new Display { Id = "unknown" } }); });
        }

        [Fact]
        public void PortableModeKeepsSettingsBesideExecutable()
        {
            string fakeApplication = Path.Combine(Path.GetTempPath(), "seamless-installed-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fakeApplication);
            try
            {
                Assert.Equal(Path.Combine(fakeApplication, "seamless-mice.ini"), Configuration.ResolvePath(fakeApplication, "profile"));
            }
            finally { Directory.Delete(fakeApplication); }
        }

        [Fact]
        public void InstalledModeStoresSettingsInTheUserProfile()
        {
            string fakeApplication = Path.Combine(Path.GetTempPath(), "seamless-installed-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fakeApplication);
            try
            {
                File.WriteAllText(Path.Combine(fakeApplication, "installed.flag"), "installed");
                Assert.Equal(Path.Combine("profile", "SeamlessMice", "seamless-mice.ini"), Configuration.ResolvePath(fakeApplication, "profile"));
            }
            finally
            {
                File.Delete(Path.Combine(fakeApplication, "installed.flag"));
                Directory.Delete(fakeApplication);
            }
        }
    }
}
