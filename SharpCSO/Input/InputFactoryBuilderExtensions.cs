// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

public static class InputFactoryBuilderExtensions
{
    public static InputFactoryBuilder AddStandardFormats(this InputFactoryBuilder builder)
        => builder
            .AddFormat<CisoInputFormat>()
            .AddFormat<ZisoInputFormat>();
}