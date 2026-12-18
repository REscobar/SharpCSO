namespace SharpCSO.Tests.Checksums;

using System.Security.Cryptography;
using SharpCSO.Checksums.Algorithms;

public sealed class Sha512AlgorithmTests() : BclChecksumAlgorithmTests(() => new Sha512Algorithm(), SHA512.HashData);
