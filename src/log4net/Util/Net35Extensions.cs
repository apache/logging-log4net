#region Apache License
//
// Licensed to the Apache Software Foundation (ASF) under one or more 
// contributor license agreements. See the NOTICE file distributed with
// this work for additional information regarding copyright ownership. 
// The ASF licenses this file to you under the Apache License, Version 2.0
// (the "License"); you may not use this file except in compliance with 
// the License. You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.
//
#endregion

#if NET35
using System.Net.Sockets;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;

namespace log4net.Util;

/// <summary>
/// Members that .NET Framework 3.5 lacks, under the names that later versions give them.
/// </summary>
internal static class Net35Extensions
{
  extension(Assembly assembly)
  {
    /// <summary>
    /// Whether the assembly was emitted in memory.
    /// </summary>
    internal bool IsDynamic => assembly is AssemblyBuilder;
  }

  /// <summary>
  /// Removes all characters.
  /// </summary>
  /// <param name="builder">The builder to empty.</param>
  /// <returns>The same builder.</returns>
  internal static StringBuilder Clear(this StringBuilder builder)
  {
    builder.Length = 0;
    return builder;
  }

  /// <summary>
  /// Closes the socket: 3.5 implements <see cref="System.IDisposable"/> explicitly.
  /// </summary>
  /// <param name="socket">The socket to close.</param>
  internal static void Dispose(this Socket socket) => socket.Close();
}
#endif
