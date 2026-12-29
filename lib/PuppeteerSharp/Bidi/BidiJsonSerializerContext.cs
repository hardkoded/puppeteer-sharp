// * MIT License
//  *
//  * Copyright (c) Darío Kondratiuk
//  *
//  * Permission is hereby granted, free of charge, to any person obtaining a copy
//  * of this software and associated documentation files (the "Software"), to deal
//  * in the Software without restriction, including without limitation the rights
//  * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
//  * copies of the Software, and to permit persons to whom the Software is
//  * furnished to do so, subject to the following conditions:
//  *
//  * The above copyright notice and this permission notice shall be included in all
//  * copies or substantial portions of the Software.
//  *
//  * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
//  * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
//  * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
//  * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
//  * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
//  * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
//  * SOFTWARE.

#if !CDP_ONLY

using System.Text.Json.Serialization;
using PuppeteerSharp.Bidi.Core;

namespace PuppeteerSharp.Bidi;

/// <summary>
/// Metadata of the commands that PuppeteerSharp adds to WebDriverBiDi.NET. The driver can't send
/// or read them without it when reflection-based serialization is disabled, as in Native AOT.
/// </summary>
/// <remarks>
/// Register the parameters and the result of each new command. The driver knows the response envelope.
/// </remarks>
[JsonSerializable(typeof(GoogCdpGetSessionParameters))]
[JsonSerializable(typeof(GoogCdpGetSessionResult))]
[JsonSerializable(typeof(GoogCdpResolveRealmParameters))]
[JsonSerializable(typeof(GoogCdpResolveRealmResult))]
[JsonSerializable(typeof(GoogCdpSendCommandParameters))]
[JsonSerializable(typeof(GoogCdpSendCommandResult))]
[JsonSerializable(typeof(PerformWheelActionsCommandParameters))]
internal partial class BidiJsonSerializerContext : JsonSerializerContext { }

#endif
