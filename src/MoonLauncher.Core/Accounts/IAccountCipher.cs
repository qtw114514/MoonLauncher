namespace MoonLauncher.Core.Accounts
{
    // 敏感字段落盘前的加解密；失败返回 false，存储层中止保存
    public interface IAccountCipher
    {
        bool TryProtect(string plainText, out string protectedText);

        bool TryUnprotect(string protectedText, out string plainText);
    }
}
