using System;
using System.Collections.Generic;
using MoonLauncher.Abstractions.Multiplayer;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class InviteReplayGuard
    {
        private readonly Dictionary<string, DateTime> _seen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Func<DateTime> _utcNow;
        private readonly TimeSpan _defaultLifetime;

        public InviteReplayGuard()
            : this(() => DateTime.UtcNow)
        {
        }

        public InviteReplayGuard(Func<DateTime> utcNow)
            : this(utcNow, TimeSpan.FromMinutes(10))
        {
        }

        public InviteReplayGuard(Func<DateTime> utcNow, TimeSpan defaultLifetime)
        {
            if (utcNow == null)
            {
                throw new ArgumentNullException("utcNow");
            }

            if (defaultLifetime <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("defaultLifetime");
            }

            _utcNow = utcNow;
            _defaultLifetime = defaultLifetime;
        }

        public bool IsReplay(string handleId)
        {
            Guid handle;
            if (!Guid.TryParse(handleId, out handle))
            {
                return false;
            }

            lock (_seen)
            {
                RemoveExpired(_utcNow());
                return _seen.ContainsKey(handle.ToString("D"));
            }
        }

        public bool TryAccept(MultiplayerInvite invite, string currentXuid)
        {
            if (invite == null || string.IsNullOrEmpty(invite.HandleId) ||
                !string.Equals(invite.InvitedXuid, currentXuid, StringComparison.Ordinal))
            {
                return false;
            }

            Guid handle;
            if (!Guid.TryParse(invite.HandleId, out handle))
            {
                return false;
            }

            DateTime now = _utcNow();
            DateTime received = invite.ReceivedAtUtc == default(DateTime) ? now : invite.ReceivedAtUtc;
            if (received > now.AddMinutes(5))
            {
                return false;
            }

            DateTime expires = invite.ExpiresAtUtc == default(DateTime) ? received.Add(_defaultLifetime) : invite.ExpiresAtUtc;
            if (expires <= now)
            {
                return false;
            }

            lock (_seen)
            {
                RemoveExpired(now);
                string key = handle.ToString("D");
                if (_seen.ContainsKey(key))
                {
                    return false;
                }

                DateTime cap = now.Add(_defaultLifetime);
                _seen.Add(key, expires < cap ? expires : cap);
                return true;
            }
        }

        private void RemoveExpired(DateTime now)
        {
            var expired = new List<string>();
            foreach (var pair in _seen)
            {
                if (pair.Value <= now)
                {
                    expired.Add(pair.Key);
                }
            }

            for (int i = 0; i < expired.Count; i++)
            {
                _seen.Remove(expired[i]);
            }
        }
    }
}
