using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using AioTieba4DotNet.Internal;

namespace AioTieba4DotNet.Session;

/// <summary>
///     贴吧账户类，包含账户凭证及设备信息
/// </summary>
internal sealed class Account
{
    private readonly object _lock = new();
    private Aes? _aesCbcCipher;
    private byte[]? _aesCbcSecKey;
    private Aes? _aesEcbCipher;
    private byte[]? _aesEcbSecKey;

    private string? _androidId;

    private string _bduss = string.Empty;
    private string? _c3Aid;
    private string? _cuid;
    private string? _cuidGalaxy2;

    private string _stoken = string.Empty;
    private string? _uuid;

    /// <summary>
    ///     构造函数
    /// </summary>
    /// <param name="bduss">BDUSS 凭证</param>
    /// <param name="stoken">STOKEN 凭证（可选）</param>
    public Account(string bduss = "", string stoken = "")
    {
        Bduss = bduss;
        Stoken = stoken;
    }

    /// <summary>
    ///     BDUSS 凭证，主登录凭证
    /// </summary>
    public string Bduss
    {
        get => _bduss;
        private set
        {
            if (!string.IsNullOrEmpty(value) && value.Length != 192)
                throw new ArgumentException($"BDUSS length should be 192, but got {value.Length}");
            _bduss = value;
        }
    }

    /// <summary>
    ///     STOKEN 凭证，部分 API 校验所需
    /// </summary>
    public string Stoken
    {
        get => _stoken;
        private set
        {
            if (!string.IsNullOrEmpty(value) && value.Length != 64)
                throw new ArgumentException($"STOKEN length should be 64, but got {value.Length}");
            _stoken = value;
        }
    }

    /// <summary>
    ///     Android ID，自动生成的 16 位 16 进制字符串
    /// </summary>
    public string AndroidId
    {
        get => Volatile.Read(ref _androidId) ?? Initialize(ref _androidId,
            static _ => Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant());
        set => Volatile.Write(ref _androidId, value);
    }

    /// <summary>
    ///     UUID，自动生成的标准 GUID
    /// </summary>
    public string Uuid
    {
        get => Volatile.Read(ref _uuid) ?? Initialize(ref _uuid, static _ => Guid.NewGuid().ToString());
        set => Volatile.Write(ref _uuid, value);
    }

    /// <summary>
    ///     当前会话的 tbs 校验码
    /// </summary>
    public string? Tbs { get; set; }

    /// <summary>
    ///     Client ID
    /// </summary>
    public string? ClientId { get; set; }

    /// <summary>
    ///     Sample ID
    /// </summary>
    public string? SampleId { get; set; }

    /// <summary>
    ///     CUID，由百度生成的设备唯一标识符
    /// </summary>
    public string Cuid
    {
        get => Volatile.Read(ref _cuid) ?? Initialize(ref _cuid, static account => "baidutiebaapp" + account.Uuid);
        set => Volatile.Write(ref _cuid, value);
    }

    /// <summary>
    ///     CUID Galaxy 2，新型设备 ID 标识
    /// </summary>
    public string CuidGalaxy2
    {
        get => Volatile.Read(ref _cuidGalaxy2) ?? Initialize(ref _cuidGalaxy2,
            static account => TbCrypto.CuidGalaxy2(account.AndroidId));
        set => Volatile.Write(ref _cuidGalaxy2, value);
    }

    /// <summary>
    ///     C3 AID
    /// </summary>
    public string? C3Aid
    {
        get => Volatile.Read(ref _c3Aid) ?? Initialize(ref _c3Aid,
            static account => TbCrypto.C3Aid(account.AndroidId, account.Uuid));
        set => Volatile.Write(ref _c3Aid, value);
    }

    /// <summary>
    ///     Z ID
    /// </summary>
    public string? ZId { get; set; }

    /// <summary>
    ///     WebSocket 通信使用的 AES-ECB 密钥
    /// </summary>
    public byte[] AesEcbSecKey
    {
        get => Volatile.Read(ref _aesEcbSecKey) ?? Initialize(ref _aesEcbSecKey,
            static _ => RandomNumberGenerator.GetBytes(31));
    }

    /// <summary>
    ///     WebSocket 通信使用的 AES-ECB 加密器
    /// </summary>
    public Aes AesEcbCipher
    {
        get => Volatile.Read(ref _aesEcbCipher) ?? Initialize(ref _aesEcbCipher, static account =>
        {
            var aes = Aes.Create();
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = DeriveTiebaWebSocketKey(account.AesEcbSecKey);
            return aes;
        });
    }

    /// <summary>
    ///     HTTP 某些协议使用的 AES-CBC 密钥
    /// </summary>
    public byte[] AesCbcSecKey
    {
        get => Volatile.Read(ref _aesCbcSecKey) ?? Initialize(ref _aesCbcSecKey,
            static _ => RandomNumberGenerator.GetBytes(16));
        set => Volatile.Write(ref _aesCbcSecKey, value);
    }

    /// <summary>
    ///     HTTP 某些协议使用的 AES-CBC 加密器
    /// </summary>
    public Aes? AesCbcCipher
    {
        get => Volatile.Read(ref _aesCbcCipher) ?? Initialize(ref _aesCbcCipher, static account =>
        {
            var aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.None;
            aes.Key = account.AesCbcSecKey;
            aes.IV = new byte[16];
            return aes;
        });
    }

    // 各属性先无锁读取。缓存未命中时共享同一把可重入锁，允许工厂读取本账户的其他延迟属性。
    internal T Initialize<T>(ref T? field, Func<Account, T> create) where T : class?
    {
        lock (_lock)
        {
            if (Volatile.Read(ref field) is { } cached) return cached;
            var value = create(this);
            Volatile.Write(ref field, value);
            return value;
        }
    }

    [SuppressMessage("Security", "S5344:Use at least 100,000 iterations here.",
        Justification =
            "Tieba websocket key derivation is protocol-defined and must stay aligned with the upstream aiotieba implementation and remote server expectations.")]
    private static byte[] DeriveTiebaWebSocketKey(byte[] secretKey)
    {
        return Rfc2898DeriveBytes.Pbkdf2(secretKey,
            new byte[] { 0xa4, 0x0b, 0xc8, 0x34, 0xd6, 0x95, 0xf3, 0x13 }, 5,
            HashAlgorithmName.SHA1, 32);
    }
}
