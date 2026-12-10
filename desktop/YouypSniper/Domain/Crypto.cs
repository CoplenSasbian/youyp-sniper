using System.Security.Cryptography;
using System.Text;
using System;

namespace YouypSniper.Domain;

/// <summary>SPEC §2.2 加密信封：AES-256-ECB(hex body) + sk 头 = RSA-PKCS1 包裹 32 位 hex 会话密钥。</summary>
public static class Crypto
{
    // 信封公钥（smali ng/a.h()，来自 SPEC §2.2）
    private const string PubHB64 = "MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA0dPEMUuou9S8aeyxraN3JmZo7VLjsoTLPGdFduQcgbVJRYJMRPbL3ju73afvqvNDURBkFDcfgkeJFfVoFugMz5aLL8Pa/kTH9ClmDYQarhf4JHo8p5XDFlcih6PEU8gKKo+XoqeAld/fOyg3GRQ6+XY5iJ+/xOsoDHuAaKhfsSY2p6Am3tt5YpYeQKFsN1da7ewb+Fp2MvVhxLKhxiazSs27x7XdFlq0KlfWXKm2RqMuR90S59547KFjEkioyF9bLh6mh8OdqTuATC2T6Ne2Q0GeNJP68jeptgzsrlCXdNisQ3Rgv/pimxfF+uSoqJLH+4PeLYwvfTUZo5QzjeMESQIDAQAB";
    // 响应解密私钥（smali ng/a.g()，PKCS#8，来自 SPEC §2.2）
    private const string PrivGB64 = "MIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQCL1i+fn62CHFUAEIlsuSU8DM4PhqjqiW4itBCne/MRfKIsDCdevuw1OHCV80ICUjd5ke+Rr7AvwO3gU88M6UjGvCrJK/krElYigJswehgjmRMJAay8tO78h2ABgwvoUfkPOP7IHJaxiUaZGGzifd2cFNNRgRN9H20HTvlzmIhgBOcSVEVmJugo2BjzOzU4/Lu10D/arOn9EeofXXpfEBAo799OTm7nqXzKMA9Egdl/8ZIPhXrbMl6CVg4syYV5t46T0W7frRw7L78b2O3inxeH2LchEjDHKDQTNiexJ/xFQVCh1iVgoIwaKBLC6LMTPh06gZVDURKJB9wnfyTJ+hpNAgMBAAECggEABykkryviGrOQtrwiDWs9uOF++9SNedUnyqcl4y25uL+FHnRQ380vE1qciVE3pB7JsHQErJUulINwqvgfti2MCIFCP6L803PQ7Vtglw7phYklLGTlj5REWLIl/G3VgkQQWPM2ONEd9mFtOBHEIaUIYCHA4H+Xm+SsFJ+6rmy1LxV9ZW5ddDeGRIgZLCIDDJtsaEuc18RbvFE2S98lha1LAdL1Una210Rw70IUH358VzsRf/jfsaFeZZGnF1n7PXw5eor5aEKguCioiTqTyRfPtege2KdcRrhUWP2+JuYhFvA6eFq3/87hHizI6/Yrg2AggYUUY6gA6eS1tjE1gqXTEQKBgQDoed+flyVnqsCX3jWYybpsUy5rBDzVZODcoVbvgEl8Xw5R7nR93+R1g2NYmDPnS5XiEKWtNNYewo6Pv2pmRMbuyKX6B41a0IsDMIG1vAqbdc7Xj91eLCfTVPqS0AiGIFJX5CWFOCs70rglG3h/nZe5hcR11ltOAWqSqRlvcGcrUwKBgQCZ/I4O4T0d7s7BJAkHo41LIo3pVA7IkRn4DQTpF1BxElnWMNv6Vov0YbnXz84cfGmq4bTOX8ueHSTP0a0JR0nMvbWukj9p8C7nGmXJuHXpLJjraHTT+O8OkE30VajEyP2CnPNryfR66oi2XpUpRcXTj7KaVb2UyResIgbWUHiP3wKBgQCQUA+UtzQeHW5/GA73cMrMMfrPrgrBgWThMTqRZHa5wRxXmgowlYrxtAU42wrlWxOJCUJ/uhvtbmMnMvEu2SUQ1/fItWV3aZvR+AudMET5anFjeUg3DHwQgWEnQAL6mBflvZfZEhwsf8uWJW5w8fhcz4A8kjuNue1Za6WBeypgRwKBgB4Ml9g1ggy2TmiIVK7F7suruY+/1Ia1MiEiwUOPRiZak2dl73eBrhwJeg+wQKN0b9Zl5zeioASB4W4gl6jI3ZDzsGGZroBI245Dq3ta4L+Y8Vp27t1ypYvtAxlcIewM4NO9Nw9gwLG/1N/pwyfjssAfOZY+hxliyJjRpw3pdC13AoGAETuOBJDCHiGqBAFL7L0ctGdynOKOC4aMxbCeWYLQWYr3FtMJ11rCib4XxfGN6k/dXAcF97ivZjs8xCSHHx4ruzAFJyF9dshpMMeZB6pWDa0NX/jB9zYMGEbFiGz6uBqCYeL028xh8Nn2tmoXl5hEK5/QuUM0XSRt9ELLjFYAm4s=";

    private const string Chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    public static string RandStr(int n)
    {
        var c = new char[n];
        for (int i = 0; i < n; i++) c[i] = Chars[RandomNumberGenerator.GetInt32(Chars.Length)];
        return new string(c);
    }

    public static string RandHex(int n) => RandomNumberGenerator.GetHexString(n, true);

    public static (string Sk, string BodyHex) MakeEnvelope(string json)
    {
        string key32 = Guid.NewGuid().ToString("N");   // 32 位小写 hex，UTF-8 恰 32 字节
        byte[] key = Encoding.UTF8.GetBytes(key32);
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PubHB64), out _);
        string sk = Convert.ToBase64String(rsa.Encrypt(key, RSAEncryptionPadding.Pkcs1));
        string bodyHex = Convert.ToHexString(AesRun(key, Encoding.UTF8.GetBytes(json), encrypt: true)).ToLowerInvariant();
        return (sk, bodyHex);
    }

    /// <summary>响应解密：sk 响应头是 RSA(**密文**，不是私钥串) + hex 体 → 明文。</summary>
    public static string DecryptResponse(string skHeader, string bodyHex)
    {
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(Convert.FromBase64String(PrivGB64), out _);   // 用内嵌私钥
        byte[] respKey = rsa.Decrypt(Convert.FromBase64String(skHeader.Trim()), RSAEncryptionPadding.Pkcs1);
        string keyStr = Encoding.UTF8.GetString(respKey);
        if (keyStr.Length is not (32 or 16))
            throw new InvalidOperationException("响应密钥长度异常: " + keyStr.Length);
        byte[] plain = AesRun(Encoding.UTF8.GetBytes(keyStr), Convert.FromHexString(bodyHex.Trim()), encrypt: false);
        return Encoding.UTF8.GetString(plain);
    }

    /// <summary>离线自检：用内嵌私钥模拟一次"响应加密→解密"往返，验证解密链路本身正确。</summary>
    public static (int Pass, int Fail, List<string> Lines) SelfTest()
    {
        var lines = new List<string>();
        int pass = 0, fail = 0;
        void Check(string name, bool ok, string detail)
        {
            if (ok) { pass++; lines.Add("[PASS] " + name + " " + detail); }
            else { fail++; lines.Add("[FAIL] " + name + " " + detail); }
        }

        try
        {
            string key32 = Guid.NewGuid().ToString("N");           // 32 位 hex，与发送端同构
            byte[] keyBytes = Encoding.UTF8.GetBytes(key32);
            string plain = "{\"code\":0,\"data\":{\"unitPrice\":1234,\"commodityInfo\":{}}}";

            using var rsa = RSA.Create();
            rsa.ImportPkcs8PrivateKey(Convert.FromBase64String(PrivGB64), out _);
            string sk = Convert.ToBase64String(rsa.Encrypt(keyBytes, RSAEncryptionPadding.Pkcs1));
            string bodyHex = Convert.ToHexString(AesRun(keyBytes, Encoding.UTF8.GetBytes(plain), true)).ToLowerInvariant();

            string got = DecryptResponse(sk, bodyHex);
            Check("响应解密往返", got == plain, "长度=" + got.Length);

            // 错误形态：把 sk 当成私钥串（旧 bug）应该报错而不是静默
            bool threw = false;
            try { DecryptResponse(PrivGB64, bodyHex); } catch { threw = true; }
            Check("错误输入会抛异常", threw, threw ? "已抛出" : "未抛出（可疑）");

            var (envSk, envBody) = MakeEnvelope(plain);
            Check("请求信封生成", envSk.Length > 300 && envBody.Length > 10 && envBody.All(Uri.IsHexDigit),
                "sk=" + envSk.Length + " body=" + envBody.Length);
        }
        catch (Exception ex)
        {
            fail++;
            lines.Add("[FAIL] 异常 " + ex.Message);
        }
        return (pass, fail, lines);
    }

    private static byte[] AesRun(byte[] key, byte[] data, bool encrypt)
    {
        using var aes = Aes.Create();
        aes.Mode = CipherMode.ECB;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = key;
        using ICryptoTransform tr = encrypt ? aes.CreateEncryptor() : aes.CreateDecryptor();
        return tr.TransformFinalBlock(data, 0, data.Length);
    }
}
