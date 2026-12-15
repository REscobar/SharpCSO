// Copyright (c). All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace SharpCSO.Input;

using System;
using System.Collections.Generic;

public sealed class InputFactoryBuilder
{
    private readonly List<IInputFormat> formats = [];

    /// <summary>Appends a format. Formats are tried in the order they are added.</summary>
    public InputFactoryBuilder AddFormat(IInputFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        this.formats.Add(format);
        return this;
    }

    public InputFactoryBuilder AddFormat<TFormat>()
        where TFormat : IInputFormat, new()
        => this.AddFormat(new TFormat());

    /// <summary>Inserts a format ahead of everything registered so far (e.g. a more specific match).</summary>
    public InputFactoryBuilder PrependFormat(IInputFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        this.formats.Insert(0, format);
        return this;
    }

    public InputFactoryBuilder RemoveFormat(string name)
    {
        this.formats.RemoveAll(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
        return this;
    }

    /// <summary>Replaces any format with the same name, or appends if none exists.</summary>
    public InputFactoryBuilder ReplaceFormat(IInputFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        int i = this.formats.FindIndex(f => string.Equals(f.Name, format.Name, StringComparison.OrdinalIgnoreCase));
        if (i >= 0)
        {
            this.formats[i] = format;
        }
        else
        {
            this.formats.Add(format);
        }

        return this;
    }

    public IInputFactory Build()
    {
        var duplicate = this.formats.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Format '{duplicate.Key}' is registered more than once.");
        }

        // Snapshot so later builder changes can't affect a factory that's already built.
        IInputFactory factory = new InputFactory(this.formats.ToArray());

        return factory;
    }
}
