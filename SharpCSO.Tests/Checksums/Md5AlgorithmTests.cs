namespace SharpCSO.Tests.Checksums;

using System.Security.Cryptography;
using SharpCSO.Checksums.Algorithms;

public sealed class Md5AlgorithmTests() : BclChecksumAlgorithmTests(() => new Md5Algorithm(), MD5.HashData);
