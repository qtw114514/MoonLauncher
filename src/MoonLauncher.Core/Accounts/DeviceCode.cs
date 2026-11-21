using System;

namespace MoonLauncher.Core.Accounts
{
    // 设备代码流程第一步的结果：用户到 VerificationUri 输入 UserCode 完成授权
    public sealed class DeviceCode
    {
        // device_code，轮询令牌端点用的凭据
        public string Code { get; set; }

        public string UserCode { get; set; }

        public string VerificationUri { get; set; }

        // 微软返回的引导文案，可直接展示
        public string Message { get; set; }

        // 轮询间隔（秒）；slow_down 时按 5 秒递增
        public int IntervalSeconds { get; set; }

        public DateTime ExpiresAtUtc { get; set; }

        // 申请与轮询必须使用同一个 Client ID
        public string ClientId { get; set; }
    }
}
