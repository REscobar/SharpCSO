namespace SharpCSO.Tests.Checksums;

using System.Security.Cryptography;
using SharpCSO.Checksums.Algorithms;

public sealed class Sha3_384AlgorithmTests() : BclChecksumAlgorithmTests(() => new Sha3_384Algorithm(), SHA3_384.HashData, () => SHA3_384.IsSupported);
