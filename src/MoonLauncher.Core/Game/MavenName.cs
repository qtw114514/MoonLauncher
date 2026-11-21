namespace MoonLauncher.Core.Game
{
    // Maven 坐标 group:artifact:version[:classifier][@ext]
    public sealed class MavenName
    {
        public string Group { get; private set; }
        public string Artifact { get; private set; }
        public string Version { get; private set; }
        public string Classifier { get; private set; }
        public string Extension { get; private set; }

        public static MavenName Parse(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            string extension = "jar";
            int at = name.IndexOf('@');
            if (at >= 0)
            {
                extension = name.Substring(at + 1);
                name = name.Substring(0, at);
            }

            string[] parts = name.Split(':');
            if (parts.Length < 3 || parts.Length > 4)
            {
                return null;
            }

            return new MavenName
            {
                Group = parts[0],
                Artifact = parts[1],
                Version = parts[2],
                Classifier = parts.Length == 4 ? parts[3] : null,
                Extension = extension,
            };
        }

        public string FileName
        {
            get
            {
                return Artifact + "-" + Version
                    + (Classifier != null ? "-" + Classifier : string.Empty)
                    + "." + Extension;
            }
        }

        // 仓库相对路径，统一 / 分隔；BMCLAPI 与官方 maven 都接受
        public string RelativePath
        {
            get { return Group.Replace('.', '/') + "/" + Artifact + "/" + Version + "/" + FileName; }
        }

        // 继承合并去重用：同一库的不同版本视为同一个，保留先出现的
        public string IdentityKey
        {
            get { return Group + ":" + Artifact + ":" + (Classifier ?? string.Empty); }
        }
    }
}
