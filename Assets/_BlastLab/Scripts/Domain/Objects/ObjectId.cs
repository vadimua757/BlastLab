using System;

namespace BlastLab.Domain
{
    /// <summary>Stable identifier of a catalog object, e.g. "block_cube". Lowercase letters, digits and '_' only.</summary>
    public readonly struct ObjectId : IEquatable<ObjectId>
    {
        public ObjectId(string value)
        {
            if (!IsValid(value))
                throw new ArgumentException($"Invalid object id '{value}'. Use lowercase letters, digits and '_'.", nameof(value));
            Value = value;
        }

        public string Value { get; }

        /// <summary>True if <paramref name="value"/> can be used as an id.</summary>
        public static bool IsValid(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64) return false;
            foreach (var c in value)
            {
                var ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
                if (!ok) return false;
            }
            return true;
        }

        public bool Equals(ObjectId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is ObjectId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value ?? "<none>";

        public static bool operator ==(ObjectId a, ObjectId b) => a.Equals(b);
        public static bool operator !=(ObjectId a, ObjectId b) => !a.Equals(b);
    }
}
