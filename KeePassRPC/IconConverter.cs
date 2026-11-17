using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using KeePass.Plugins;
using KeePassLib;
using KeePassLib.Utility;
using KeePassRPC.JsonRpc;
using KeePassRPC.Models.DataExchange;
using KeePassRPC.Models.DataExchange.V2;
using Icon = KeePassRPC.Models.DataExchange.V2.Icon;

namespace KeePassRPC
{
    public class IconConverter
    {
        /// <summary>Largest edge, in pixels, of a custom icon embedded inline in a v1/v2 entry or group DTO.</summary>
        public const int InlineIconMaxSize = 16;

        /// <summary>Largest edge, in pixels, of a custom icon sent as an icon reference (KPRPC_FEATURE_ICON_REFERENCES).</summary>
        public const int IconReferenceMaxSize = 64;

        private IPluginHost host;
        private KeePassRPCExt KeePassRPCPlugin;
        private string[] _standardIconsBase64;

        public IconConverter(IPluginHost host, KeePassRPCExt plugin, string[] _standardIconsBase64)
        {
            this.host = host;
            KeePassRPCPlugin = plugin;
            this._standardIconsBase64 = _standardIconsBase64;
        }


        private static object iconSavingLock = new object();

        public IconData[] Base64StandardIconsUnknownToClient(ClientMetadata clientMetadata)
        {
            var highestIndex = HighestKnownStandardIconIndex(clientMetadata);

            return BuildUnknownIconData(_standardIconsBase64, highestIndex);
        }

        /// <summary>
        /// Builds the standard icons the client does not yet know about. Ids are the
        /// absolute index into the source array, so the first returned id is
        /// <paramref name="highestKnownIndex"/> (not 0) when earlier icons are already known.
        /// Host-free so it can be unit tested.
        /// </summary>
        public static IconData[] BuildUnknownIconData(string[] standardIconsBase64, int highestKnownIndex)
        {
            if (standardIconsBase64 == null)
                return new IconData[0];

            return standardIconsBase64.Skip(highestKnownIndex).Select((data, index) => new IconData
            {
                Id = (index + highestKnownIndex).ToString(),
                Icon = data
            }).ToArray();
        }

        private int HighestKnownStandardIconIndex(ClientMetadata clientMetadata)
        {
            if (clientMetadata != null && clientMetadata.Features != null)
            {
                if (clientMetadata.Features.Contains("KPRPC_FEATURE_ICON_SET_1"))
                {
                    return 68;
                }
            }

            return 0;
        }

        /// <summary>
        /// extract the current icon information for this entry
        /// </summary>
        /// <param name="customIconUUID"></param>
        /// <param name="iconId"></param>
        /// <returns></returns>
        public Icon iconToDto(ClientMetadata clientMetadata, PwUuid customIconUUID, PwIcon iconId)
        {
            if ((clientMetadata != null && clientMetadata.Features != null &&
                 clientMetadata.Features.Contains("KPRPC_FEATURE_ICON_REFERENCES")))
            {
                if (!ReferenceEquals(customIconUUID, PwUuid.Zero))
                {
                    return new Icon
                    {
                        RefId = customIconUUID.ToHexString()
                    };
                }
                return new Icon
                {
                    Index = ((int)iconId).ToString()
                };
            }
            return new Icon
            {
                Base64 = iconToBase64(customIconUUID, iconId, InlineIconMaxSize)
            };
        }


        /// <summary>
        /// extract the current icon information for this entry
        /// </summary>
        /// <param name="customIconUUID"></param>
        /// <param name="iconId"></param>
        /// <returns></returns>
        public string iconToBase64(PwUuid customIconUUID, PwIcon iconId, int maxImageSize)
        {
            Image icon = null;

            if (!ReferenceEquals(customIconUUID, PwUuid.Zero))
            {
                // Cached per size: the same custom icon may be sent inline at 16px and as a 64px
                // reference, so the two encodings must never be handed out for each other.
                Tuple<PwUuid, int> customKey = Tuple.Create(customIconUUID, maxImageSize);
                string cachedBase64 = IconCache<Tuple<PwUuid, int>>.GetIconEncoding(customKey);
                if (!string.IsNullOrEmpty(cachedBase64))
                    return cachedBase64;

                // Inline icons are scaled by KeePass to exactly 16x16, as they always have been. Larger
                // icons are fetched at their original size and only downscaled if they exceed the cap.
                int requestedSize = maxImageSize <= InlineIconMaxSize ? maxImageSize : -1;
                object[] delParams = { customIconUUID, requestedSize };
                object invokeResult = host.MainWindow.Invoke(
                    new KeePassRPCExt.GetCustomIconDelegate(
                        KeePassRPCPlugin.GetCustomIcon), delParams);
                if (invokeResult != null)
                {
                    icon = (Image)invokeResult;
                }

                if (icon != null)
                {
                    // we found an icon but it wasn't in the cache so lets
                    // calculate its base64 encoding and then add it to the cache
                    string customImageData = encodePng(icon, maxImageSize);
                    IconCache<Tuple<PwUuid, int>>.AddIcon(customKey, customImageData);
                    return customImageData;
                }
            }

            // this happens if we didn't want to or couldn't find a custom icon
            int iconIdInt = (int)iconId;
            PwUuid uuid = new PwUuid(new[]
            {
                (byte)(iconIdInt & 0xFF), (byte)(iconIdInt & 0xFF),
                (byte)(iconIdInt & 0xFF), (byte)(iconIdInt & 0xFF),
                (byte)(iconIdInt >> 8 & 0xFF), (byte)(iconIdInt >> 8 & 0xFF),
                (byte)(iconIdInt >> 8 & 0xFF), (byte)(iconIdInt >> 8 & 0xFF),
                (byte)(iconIdInt >> 16 & 0xFF), (byte)(iconIdInt >> 16 & 0xFF),
                (byte)(iconIdInt >> 16 & 0xFF), (byte)(iconIdInt >> 16 & 0xFF),
                (byte)(iconIdInt >> 24 & 0xFF), (byte)(iconIdInt >> 24 & 0xFF),
                (byte)(iconIdInt >> 24 & 0xFF), (byte)(iconIdInt >> 24 & 0xFF)
            });

            string cachedStandardBase64 = IconCache<PwUuid>.GetIconEncoding(uuid);
            if (!string.IsNullOrEmpty(cachedStandardBase64))
                return cachedStandardBase64;

            object[] standardParams = { (int)iconId };
            object standardResult = host.MainWindow.Invoke(
                new KeePassRPCExt.GetIconDelegate(
                    KeePassRPCPlugin.GetIcon), standardParams);
            if (standardResult == null)
                return "";

            // Standard icons are sent as KeePass supplies them, so no size cap is applied
            string imageData = encodePng((Image)standardResult, int.MaxValue);
            IconCache<PwUuid>.AddIcon(uuid, imageData);
            return imageData;
        }

        /// <summary>
        /// PNG-encodes an icon, downscaling it only if either edge exceeds maxImageSize.
        /// Never disposes the source image: custom icon images are owned and cached by KeePassLib.
        /// </summary>
        private static string encodePng(Image icon, int maxImageSize)
        {
            Size target = IconTargetSize(icon.Width, icon.Height, maxImageSize);

            using (MemoryStream ms = new MemoryStream())
            {
                lock (iconSavingLock)
                {
                    if (target.Width == icon.Width && target.Height == icon.Height)
                    {
                        icon.Save(ms, ImageFormat.Png);
                    }
                    else
                    {
                        using (Image scaled = new Bitmap(icon, target))
                        {
                            scaled.Save(ms, ImageFormat.Png);
                        }
                    }
                }

                return Convert.ToBase64String(ms.ToArray());
            }
        }

        /// <summary>
        /// The size an icon is encoded at so that neither edge exceeds maxImageSize. Never enlarges.
        /// Host-free so it can be unit tested.
        /// </summary>
        public static Size IconTargetSize(int width, int height, int maxImageSize)
        {
            return new Size(Math.Min(maxImageSize, width), Math.Min(maxImageSize, height));
        }

        /// <summary>
        /// Finds the open database that holds the custom icon with the given UUID: the active
        /// database first, then the others. Custom icon UUIDs are globally unique. Host-free so it can be unit tested.
        /// </summary>
        /// <returns>the database holding the icon, or null if none holds it</returns>
        public static PwDatabase FindDatabaseWithCustomIcon(PwDatabase active, IEnumerable<PwDatabase> openDatabases, PwUuid uuid)
        {
            if (uuid == null)
                return null;

            if (active != null && active.GetCustomIconIndex(uuid) >= 0)
                return active;

            if (openDatabases != null)
            {
                foreach (PwDatabase db in openDatabases)
                {
                    if (db != null && db.GetCustomIconIndex(uuid) >= 0)
                        return db;
                }
            }

            return null;
        }

        /// <summary>
        /// converts a DTO Icon to the relevant icon for this entry
        /// </summary>
        /// <param name="icon">DTO representation of the icon</param>
        /// <param name="customIconUUID">UUID of the generated custom icon; may be Zero</param>
        /// <param name="iconId">PwIcon of the matched standard icon; ignore if customIconUUID != Zero</param>
        /// <returns>true if the supplied Icon was converted into a customIcon 
        /// or matched with a standard icon.</returns>
        public bool dtoToIcon(ClientMetadata clientMetadata, PwDatabase db, Icon icon, ref PwUuid customIconUUID, ref PwIcon iconId)
        {
            iconId = PwIcon.Key;
            customIconUUID = PwUuid.Zero;
            if (!String.IsNullOrEmpty(icon.Index))
            {
                try
                {
                    iconId = (PwIcon)int.Parse(icon.Index);
                    return true;
                }
                catch
                {
                    // ignore
                }
            }
            if (!String.IsNullOrEmpty(icon.RefId))
            {
                try
                {
                    customIconUUID = new PwUuid(MemUtil.HexStringToByteArray(icon.RefId));
                    return true;
                }
                catch
                {
                    // ignore
                }
            }
            return base64ToIcon(clientMetadata, db, icon.Base64, ref customIconUUID, ref iconId);
        }

        /// <summary>
        /// converts a string to the relevant icon for this entry
        /// </summary>
        /// <param name="imageData">base64 representation of the image</param>
        /// <param name="customIconUUID">UUID of the generated custom icon; may be Zero</param>
        /// <param name="iconId">PwIcon of the matched standard icon; ignore if customIconUUID != Zero</param>
        /// <returns>true if the supplied imageData was converted into a customIcon 
        /// or matched with a standard icon.</returns>
        public bool base64ToIcon(ClientMetadata clientMetadata, PwDatabase db, string imageData, ref PwUuid customIconUUID,
            ref PwIcon iconId)
        {
            iconId = PwIcon.Key;
            customIconUUID = PwUuid.Zero;

            // New custom icons go into the database the entry is being written to, not the active one
            PwDatabase targetDb = db ?? host.Database;

            for (int i = 0; i < _standardIconsBase64.Length; i++)
            {
                string item = _standardIconsBase64[i];
                if (item == imageData)
                {
                    iconId = (PwIcon)i;
                    return true;
                }
            }

            // Although other clients could connect and suffer performance issues due to the larger image
            // sizes being potentially sent more than once, it's not a critical backwards incompatible
            // change so we use the current client's capabilities as a rough indicator of whether we can
            // safely store and deliver higher quality icons to all clients in future, at least for the
            // object we are currently handling.
            var maxImageSize = (clientMetadata != null && clientMetadata.Features != null &&
                                clientMetadata.Features.Contains("KPRPC_FEATURE_ICON_REFERENCES"))
                ? IconReferenceMaxSize
                : InlineIconMaxSize;

            try
            {
                //MemoryStream id = new MemoryStream();
                //icon.Save(ms, System.Drawing.Imaging.ImageFormat.Png);

                using (Image img = GfxUtil.LoadImage(Convert.FromBase64String(imageData)))
                    // Should already be a Bitmap but we clone it anyway
                using (Image imgNew = new Bitmap(img, IconTargetSize(img.Width, img.Height, maxImageSize)))
                using (MemoryStream ms = new MemoryStream())
                {
                    // No need to lock here because we've created a new Bitmap 
                    // (KeePass.UI.UIUtil.LoadImage has no caching or fancy stuff)
                    imgNew.Save(ms, ImageFormat.Png);

                    byte[] msByteArray = ms.ToArray();

                    foreach (PwCustomIcon item in targetDb.CustomIcons)
                    {
                        // re-use existing custom icon if it's already in the database
                        // (This will probably fail if database is used on 
                        // both 32 bit and 64 bit machines - not sure why...)
                        if (MemUtil.ArraysEqual(msByteArray, item.ImageDataPng))
                        {
                            customIconUUID = item.Uuid;
                            targetDb.UINeedsIconUpdate = true;
                            return true;
                        }
                    }

                    PwCustomIcon pwci = new PwCustomIcon(new PwUuid(true), msByteArray);
                    targetDb.CustomIcons.Add(pwci);

                    customIconUUID = pwci.Uuid;
                    targetDb.UINeedsIconUpdate = true;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}