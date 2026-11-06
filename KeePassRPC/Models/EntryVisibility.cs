using System.Linq;
using KeePassRPC.Models.Persistent;
using KeePassRPC.Models.Shared;

namespace KeePassRPC.Models
{
    public static class EntryVisibility
    {
        // An entry is hidden from Kee if its config contains a Hide matcher.
        // Null-tolerant: a null config, a null matcher list or null elements never count as hidden.
        public static bool IsHiddenFromClient(EntryConfigv2 conf)
        {
            if (conf == null || conf.MatcherConfigs == null)
                return false;

            return conf.MatcherConfigs.Any(mc => mc != null && mc.MatcherType == EntryMatcherType.Hide);
        }
    }
}
