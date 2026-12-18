namespace SharpCSO.Tests.Checksums;

using System.Security.Cryptography;
using SharpCSO.Checksums.Algorithms;

public sealed class Sha3_256AlgorithmTests() : BclChecksumAlgorithmTests(() => new Sha3_256Algorithm(), SHA3_256.HashData, () => SHA3_256.IsSupported);
