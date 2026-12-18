namespace SharpCSO.Tests.Checksums;

using System.Security.Cryptography;
using SharpCSO.Checksums.Algorithms;

public sealed class Sha3_512AlgorithmTests() : BclChecksumAlgorithmTests(() => new Sha3_512Algorithm(), SHA3_512.HashData, () => SHA3_512.IsSupported);
