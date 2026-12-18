namespace SharpCSO.Tests.Checksums;

using System.Security.Cryptography;
using SharpCSO.Checksums.Algorithms;

public sealed class Sha384AlgorithmTests() : BclChecksumAlgorithmTests(() => new Sha384Algorithm(), SHA384.HashData);
