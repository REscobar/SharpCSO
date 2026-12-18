namespace SharpCSO.Tests.Checksums;

using System.Security.Cryptography;
using SharpCSO.Checksums.Algorithms;

public sealed class Sha1AlgorithmTests() : BclChecksumAlgorithmTests(() => new Sha1Algorithm(), SHA1.HashData);
