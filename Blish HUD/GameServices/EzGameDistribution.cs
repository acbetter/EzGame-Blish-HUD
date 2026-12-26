using System;

namespace Blish_HUD {
    internal static class EzGameDistribution {

        public const string PackageRepositoryUrl = "/packages/blish/";
        public const string SpoiledModulesUrl    = PackageRepositoryUrl + "spoiled.json";
        public const string CoreVersionsUrl      = PackageRepositoryUrl + "versions.json?cv={0}";
        public const string ActiveFestivalsUrl   = PackageRepositoryUrl + "general/getactivefestivals";
        public const string BuildInfoUrl         = PackageRepositoryUrl + "general/getbuildinfo";

        public static bool IsArtifactUrl(string value) {
            try { BlishMirrors.Artifact(value, "blish"); return true; }
            catch (System.IO.InvalidDataException) { return false; }
        }
    }
}
