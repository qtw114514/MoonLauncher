using System;
using MoonLauncher.PluginHost;
using Xunit;

namespace MoonLauncher.Tests.Plugins
{
    public sealed class HostSandboxTests
    {
        private const uint AuditArchX86_64 = 0xC000003E;
        private const uint AuditArchArm64 = 0xC00000B7;
        private const uint AuditArchI386 = 0x40000003;
        private const uint KillProcess = 0x80000000;
        private const uint Errno = 0x00050001;
        private const uint Allow = 0x7FFF0000;

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SeccompKillsForeignArchitectures(bool arm)
        {
            HostSandbox.SockFilter[] filters = HostSandbox.BuildSeccompFilters(arm);
            uint expected = arm ? AuditArchArm64 : AuditArchX86_64;
            uint wrong = arm ? AuditArchX86_64 : AuditArchArm64;

            Assert.Equal(KillProcess, Evaluate(filters, wrong, 0));
            Assert.Equal(KillProcess, Evaluate(filters, AuditArchI386, 59));
            Assert.Equal(Allow, Evaluate(filters, expected, 0));
        }

        [Theory]
        [InlineData(0x4000003Bu)] // x32 execve
        [InlineData(0x40000029u)] // x32 socket
        [InlineData(0x40000001u)] // x32 write
        public void SeccompKillsX32SyscallsOnX86_64(uint syscall)
        {
            HostSandbox.SockFilter[] filters = HostSandbox.BuildSeccompFilters(false);
            Assert.Equal(KillProcess, Evaluate(filters, AuditArchX86_64, syscall));
        }

        [Fact]
        public void SeccompReturnsErrnoForBlockedSyscalls()
        {
            Assert.Equal(Errno, Evaluate(HostSandbox.BuildSeccompFilters(false), AuditArchX86_64, 59));
            Assert.Equal(Errno, Evaluate(HostSandbox.BuildSeccompFilters(false), AuditArchX86_64, 41));
            Assert.Equal(Errno, Evaluate(HostSandbox.BuildSeccompFilters(true), AuditArchArm64, 221));
            Assert.Equal(Errno, Evaluate(HostSandbox.BuildSeccompFilters(true), AuditArchArm64, 198));
        }

        [Fact]
        public void MacOsProfileDeniesByDefaultAndAlwaysBlocksNetwork()
        {
            string profile = HostSandbox.BuildMacOsProfile("/opt/moon host/", "/opt/moon host/plugin/plugin.dll", "/opt/moon host/plugin/data");

            Assert.StartsWith("(version 1)(deny default)", profile, StringComparison.Ordinal);
            Assert.Contains("(deny network-outbound)", profile, StringComparison.Ordinal);
            Assert.Contains("(allow file-write* (subpath \"/opt/moon host/plugin/data\"))", profile, StringComparison.Ordinal);
            Assert.DoesNotContain("(allow default)", profile, StringComparison.Ordinal);
            Assert.DoesNotContain("/tmp", profile, StringComparison.Ordinal);
            Assert.DoesNotContain("/var/folders", profile, StringComparison.Ordinal);
        }

        [Fact]
        public void MacOsProfileEscapesQuotesAndBackslashes()
        {
            string profile = HostSandbox.BuildMacOsProfile("/opt/moon", "/opt/moon/p\"lug.dll", "/opt/moon/p\\rivate\"x");

            Assert.Contains("(allow file-write* (subpath \"/opt/moon/p\\\\rivate\\\"x\"))", profile, StringComparison.Ordinal);
        }

        private static uint Evaluate(HostSandbox.SockFilter[] filters, uint arch, uint nr)
        {
            uint accumulator = 0;
            int pc = 0;
            while (pc < filters.Length)
            {
                HostSandbox.SockFilter filter = filters[pc];
                switch (filter.Code)
                {
                    case 0x20: // BPF_LD | BPF_W | BPF_ABS (offset 4 = arch, offset 0 = nr)
                        accumulator = filter.K == 4 ? arch : nr;
                        pc++;
                        break;
                    case 0x15: // BPF_JMP | BPF_JEQ | BPF_K
                        pc += (accumulator == filter.K ? filter.Jt : filter.Jf) + 1;
                        break;
                    case 0x45: // BPF_JMP | BPF_JSET | BPF_K
                        pc += ((accumulator & filter.K) != 0 ? filter.Jt : filter.Jf) + 1;
                        break;
                    case 0x06: // BPF_RET | BPF_K
                        return filter.K;
                    default:
                        throw new InvalidOperationException("unsupported seccomp opcode: " + filter.Code);
                }
            }

            throw new InvalidOperationException("seccomp filter terminated without a return instruction");
        }
    }
}
