using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MoonLauncher.Core.Updates
{
    public sealed class SemanticVersion : IComparable<SemanticVersion>, IEquatable<SemanticVersion>
    {
        private static readonly Regex Pattern = new Regex(
            @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-((?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*))?(?:\+([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?$",
            RegexOptions.CultureInvariant);

        private readonly string[] _prerelease;

        private SemanticVersion(int major, int minor, int patch, string[] prerelease, string build, string text)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
            _prerelease = prerelease;
            Build = build;
            Text = text;
        }

        public int Major { get; private set; }
        public int Minor { get; private set; }
        public int Patch { get; private set; }
        public string Build { get; private set; }
        public string Text { get; private set; }
        public bool IsPrerelease { get { return _prerelease.Length != 0; } }

        public static SemanticVersion Parse(string text)
        {
            SemanticVersion version;
            if (!TryParse(text, out version))
            {
                throw new FormatException("invalid SemVer: " + text);
            }

            return version;
        }

        public static bool TryParse(string text, out SemanticVersion version)
        {
            version = null;
            if (text == null)
            {
                return false;
            }

            Match match = Pattern.Match(text);
            if (!match.Success)
            {
                return false;
            }

            int major;
            int minor;
            int patch;
            if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out major)
                || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out minor)
                || !int.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out patch))
            {
                return false;
            }

            string prerelease = match.Groups[4].Value;
            version = new SemanticVersion(
                major,
                minor,
                patch,
                prerelease.Length == 0 ? new string[0] : prerelease.Split('.'),
                match.Groups[5].Value,
                text);
            return true;
        }

        public int CompareTo(SemanticVersion other)
        {
            if (other == null)
            {
                return 1;
            }

            int result = Major.CompareTo(other.Major);
            if (result != 0) return result;
            result = Minor.CompareTo(other.Minor);
            if (result != 0) return result;
            result = Patch.CompareTo(other.Patch);
            if (result != 0) return result;
            if (IsPrerelease != other.IsPrerelease)
            {
                return IsPrerelease ? -1 : 1;
            }

            for (int i = 0; i < Math.Min(_prerelease.Length, other._prerelease.Length); i++)
            {
                result = CompareIdentifier(_prerelease[i], other._prerelease[i]);
                if (result != 0) return result;
            }

            return _prerelease.Length.CompareTo(other._prerelease.Length);
        }

        public bool Equals(SemanticVersion other)
        {
            return CompareTo(other) == 0;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as SemanticVersion);
        }

        public override int GetHashCode()
        {
            int hash = Major * 397 ^ Minor;
            hash = hash * 397 ^ Patch;
            for (int i = 0; i < _prerelease.Length; i++)
            {
                hash = hash * 397 ^ StringComparer.Ordinal.GetHashCode(_prerelease[i]);
            }

            return hash;
        }

        public override string ToString()
        {
            return Text;
        }

        public static bool operator >(SemanticVersion left, SemanticVersion right)
        {
            return left != null && left.CompareTo(right) > 0;
        }

        public static bool operator <(SemanticVersion left, SemanticVersion right)
        {
            return left != null && left.CompareTo(right) < 0;
        }

        private static int CompareIdentifier(string left, string right)
        {
            bool leftNumeric = IsNumeric(left);
            bool rightNumeric = IsNumeric(right);
            if (leftNumeric && rightNumeric)
            {
                int length = left.Length.CompareTo(right.Length);
                return length != 0 ? length : StringComparer.Ordinal.Compare(left, right);
            }

            if (leftNumeric != rightNumeric) return leftNumeric ? -1 : 1;
            return StringComparer.Ordinal.Compare(left, right);
        }

        private static bool IsNumeric(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] < '0' || value[i] > '9') return false;
            }

            return value.Length != 0;
        }
    }
}
