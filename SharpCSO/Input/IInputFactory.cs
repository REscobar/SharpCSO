// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

public interface IInputFactory
{
    ValueTask<IInput> CreateAsync(IInputSource source, CancellationToken cancellationToken);
}
