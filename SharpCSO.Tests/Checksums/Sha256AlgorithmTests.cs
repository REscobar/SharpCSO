namespace SharpCSO.Tests.Checksums;

using System.Security.Cryptography;
using SharpCSO.Checksums.Algorithms;

public sealed class Sha256AlgorithmTests() : BclChecksumAlgorithmTests(() => new Sha256Algorithm(), SHA256.HashData);
