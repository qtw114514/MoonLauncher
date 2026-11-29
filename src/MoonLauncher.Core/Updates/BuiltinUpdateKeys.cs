using System.Collections.Generic;

namespace MoonLauncher.Core.Updates
{
    // 发布签名公钥，与 release/private/release-key.public.xml 同源；私钥只留在发布机
    public static class BuiltinUpdateKeys
    {
        public const string PublicKeyXml =
            "<RSAKeyValue><Modulus>zC7Ay/VNWy4uFEzGAb76eSJX0vlaRC9KdfcB1ri3t8huSqL1oziNiLTnZvXKtr3YVheXxBceUkC0Xe1kLul0Whl2LR8XmwPZeX4sPQhudSP0PCZrJ599kfbny2owb2s6Xr8Kree1GvZ9roqWp9EGIyRF2Q76BZitRGNEo2E8i+9fnqILPq/D/es7CFpkAbjM+Kx47Sy89AFHnng7a5sPFBWL3fDPOF8RSfejgLZuuR46WPTwT58HCsd24C3PFQUvuPm6wqqqKgBBwUW1I0j7tqpb7cdAwvPS3IiHogwxSprytPsrQESRZT/abl4zZREEIlsX8qTHOJ3lmY1br5fAw9yZOE86xAdKofyu3o7RwnfcKvFXZXPEz5b94VTPec1WbzPNLkiMbieeUhnBDsPpA+fFmkN1rDJ8J4l3zK+GkAHH0tOtDYxpKXAd3vzmNtABoSpFGFrzcjNdbPElDkqpFpiNKVNHBFq4KPGF+zqYS0o+CGu6iPR6InBjpmHLk2C9</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

        private static readonly IList<UpdatePublicKey> Trusted =
            new List<UpdatePublicKey>
            {
                new UpdatePublicKey(FeedSignature.Fingerprint(PublicKeyXml), FeedSignature.NormalizePublicKey(PublicKeyXml)),
            };

        public static IList<UpdatePublicKey> Keys
        {
            get { return new List<UpdatePublicKey>(Trusted); }
        }
    }
}
