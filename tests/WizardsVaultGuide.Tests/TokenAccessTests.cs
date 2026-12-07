using System.IO;
using System.Linq;
using System.Reflection;
using WizardsVaultGuide.Services;
using Xunit;

namespace WizardsVaultGuide.Tests {

    /// <summary>
    /// The module reads its API subtoken through non-public members of Gw2Sharp and Blish HUD.
    /// These tests fail when an upgrade renames or removes those members.
    /// </summary>
    public class TokenAccessTests {

        [Fact]
        public void Gw2Sharp_client_still_exposes_its_connection() {
            var connection = new Gw2Sharp.Connection("test-token");
            var client     = new Gw2Sharp.Gw2Client(connection);

            Assert.NotNull(TokenAccess.FindConnectionProperty(client.WebApi.V2.GetType()));
            Assert.Equal("test-token", TokenAccess.FromClient(client.WebApi.V2));
        }

        [Fact]
        public void Blish_api_manager_still_holds_a_managed_connection() {
            string exe = typeof(TokenAccessTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                                                 .Single(a => a.Key == "BlishHudExe").Value;
            Assert.True(File.Exists(exe), $"Blish HUD.exe not found at {exe}");

            var blish   = Assembly.LoadFrom(exe);
            var manager = blish.GetType("Blish_HUD.Modules.Managers.Gw2ApiManager", throwOnError: true);
            var field   = manager.GetField(TokenAccess.ManagerConnectionField, TokenAccess.Flags);

            Assert.NotNull(field);
            Assert.Equal("Blish_HUD.Gw2WebApi.ManagedConnection", field.FieldType.FullName);
            Assert.NotNull(TokenAccess.FindConnectionProperty(field.FieldType));
        }
    }
}
