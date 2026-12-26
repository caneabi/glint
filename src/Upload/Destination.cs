using System;

namespace Glint
{
    class Destination
    {
        public static readonly string[] SecretFields = {
            "url", "token", "accessKey", "secretKey", "headers", "urlParams", "bodyArgs", "bodyText", "zPassword"
        };
        public static readonly string[] Fields = {
            "type", "name", "url", "token", "account", "accessKey", "secretKey", "bucket", "region",
            "publicUrl", "prefix", "field", "headers", "jsonPath", "hotkey", "allowHttp",
            "title", "description", "color", "footer", "footerIcon", "method", "urlParams",
            "bodyType", "bodyArgs", "bodyText", "urlTemplate", "thumbUrl", "deleteUrl", "errorMsg",
            "zFormat", "zExtensionless", "zOriginalName", "zCompressType", "zCompressQuality",
            "zMaxViews", "zExpiry", "zPassword", "zDomain", "zFolder"
        };

        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Type = "zipline"; // zipline | r2 | s3 | discord | custom
        public string Name = "", Url = "", Token = "", Account = "", AccessKey = "", SecretKey = "", Bucket = "", Region = "";
        public string PublicUrl = "", Prefix = "", Field = "file", Headers = "", JsonPath = "", Hotkey = "", AllowHttp = "";
        public string Title = "", Description = "", Color = "", Footer = "", FooterIcon = "", Method = "", UrlParams = "";
        public string BodyType = "", BodyArgs = "", BodyText = "", UrlTemplate = "", ThumbUrl = "", DeleteUrl = "", ErrorMsg = "";
        public string ZFormat = "", ZExtensionless = "", ZOriginalName = "", ZCompressType = "", ZCompressQuality = "";
        public string ZMaxViews = "", ZExpiry = "", ZPassword = "", ZDomain = "", ZFolder = "";

        public string TypeName
        {
            get { return Type == "zipline" ? "Zipline" : Type == "r2" ? "Cloudflare R2" : Type == "s3" ? "S3" : Type == "discord" ? "Discord" : L.T("Custom"); }
        }

        public string Get(string f)
        {
            string missing = "";
            return Lookup(f, ref missing);
        }

        public void Set(string f, string v)
        {
            string missing = "";
            Lookup(f, ref missing) = v;
        }

        // Unknown keys use the caller's local so reads return "" and writes are discarded.
        ref string Lookup(string f, ref string missing)
        {
            switch (f)
            {
                case "type": return ref Type;
                case "name": return ref Name;
                case "url": return ref Url;
                case "token": return ref Token;
                case "account": return ref Account;
                case "accessKey": return ref AccessKey;
                case "secretKey": return ref SecretKey;
                case "bucket": return ref Bucket;
                case "region": return ref Region;
                case "publicUrl": return ref PublicUrl;
                case "prefix": return ref Prefix;
                case "field": return ref Field;
                case "headers": return ref Headers;
                case "jsonPath": return ref JsonPath;
                case "hotkey": return ref Hotkey;
                case "allowHttp": return ref AllowHttp;
                case "title": return ref Title;
                case "description": return ref Description;
                case "color": return ref Color;
                case "footer": return ref Footer;
                case "footerIcon": return ref FooterIcon;
                case "method": return ref Method;
                case "urlParams": return ref UrlParams;
                case "bodyType": return ref BodyType;
                case "bodyArgs": return ref BodyArgs;
                case "bodyText": return ref BodyText;
                case "urlTemplate": return ref UrlTemplate;
                case "thumbUrl": return ref ThumbUrl;
                case "deleteUrl": return ref DeleteUrl;
                case "errorMsg": return ref ErrorMsg;
                case "zFormat": return ref ZFormat;
                case "zExtensionless": return ref ZExtensionless;
                case "zOriginalName": return ref ZOriginalName;
                case "zCompressType": return ref ZCompressType;
                case "zCompressQuality": return ref ZCompressQuality;
                case "zMaxViews": return ref ZMaxViews;
                case "zExpiry": return ref ZExpiry;
                case "zPassword": return ref ZPassword;
                case "zDomain": return ref ZDomain;
                case "zFolder": return ref ZFolder;
                default: return ref missing;
            }
        }

        public Destination Clone() { return (Destination)MemberwiseClone(); }
    }
}
