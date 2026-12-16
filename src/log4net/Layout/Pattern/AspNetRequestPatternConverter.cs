#if !NETSTANDARD2_0_OR_GREATER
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

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Web;
using log4net.Core;
using log4net.Util;

namespace log4net.Layout.Pattern;

/// <summary>
/// Converter for <c>%aspnet-request</c>: parameters of <see cref="HttpContext.Request" />.
/// </summary>
/// <remarks>
/// Form fields appear only after the application has read the body to its end with
/// <c>HttpRequest.GetBufferedInputStream</c>, so that the layout never loads the body from the client.
/// The .NET Framework 4.0 runtime cannot tell, so there they never appear.
/// </remarks>
/// <author>Ron Grabowski</author>
[SuppressMessage("Microsoft.Performance", "CA1812:AvoidUninstantiatedInternalClasses", Justification = "Reflection")]
internal sealed class AspNetRequestPatternConverter : AspNetPatternLayoutConverter
{
  /// <summary>
  /// Shows data of the current request, so it registers the request capture.
  /// </summary>
  public AspNetRequestPatternConverter()
    : base(isRequestScoped: true)
  { }

  /// <summary>
  /// Writes the request value that <see cref="PatternConverter.Option"/> names, or the names of all request values.
  /// </summary>
  /// <param name="writer"><see cref="TextWriter" /> that will receive the formatted result.</param>
  /// <param name="loggingEvent">The <see cref="LoggingEvent" /> on which the pattern converter should be executed.</param>
  /// <param name="httpContext">The <see cref="HttpContext" /> under which the ASP.Net request is running.</param>
  /// <remarks>
  /// Without an option the output has the names only, not the values.
  /// </remarks>
  protected override void Convert(TextWriter writer, LoggingEvent loggingEvent, HttpContext httpContext)
  {
    object? value;
    try
    {
      HttpRequest request = httpContext.Request;
      // Unvalidated reads past ASP.NET request validation, which throws on content like "<script>".
      value = Option is null ? request.GetUnvalidatedValues() : request.GetUnvalidatedValue(Option);
    }
    catch (Exception e) when (e is HttpException or InvalidOperationException)
    {
      // No readable request, as in IIS integrated mode during Application_Start, or more names than
      // aspnet:MaxHttpCollectionKeys allows.
      writer.Write(SystemInfo.NotAvailableText);
      return;
    }

    WriteObject(writer, loggingEvent.Repository, value);
  }
}

#endif // NET462_OR_GREATER