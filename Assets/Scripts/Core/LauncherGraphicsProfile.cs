using System;
using System.Collections.Generic;

namespace CS2Prototype.Core
{
    public enum LauncherGraphicsProfile { Saved = 0, Competitive = 1, Balanced = 2, LowSpec = 3 }

    public static class LauncherGraphicsProfiles
    {
        public static LauncherGraphicsProfile Read(IEnumerable<string> args,string fallback)
        {
            const string prefix="--mirage-profile=";
            if(args!=null)
                foreach(string arg in args)
                    if(arg!=null&&arg.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return Parse(arg.Substring(prefix.Length));
            return Parse(fallback);
        }
        private static LauncherGraphicsProfile Parse(string name)=>name?.ToLowerInvariant() switch
        {
            "competitive"=>LauncherGraphicsProfile.Competitive,
            "balanced"=>LauncherGraphicsProfile.Balanced,
            "low-spec"=>LauncherGraphicsProfile.LowSpec,
            _=>LauncherGraphicsProfile.Saved
        };
    }
}
