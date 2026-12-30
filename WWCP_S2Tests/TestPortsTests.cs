/*
 * Copyright (c) 2014-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of WWCP S2 <https://github.com/OpenChargingCloud/WWCP_S2>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using System.Net.Sockets;

#endregion

namespace cloud.charging.open.protocols.S2.Tests
{

    /// <summary>
    /// The ports of the test servers: nobody else gets them between the moment they are chosen
    /// and the moment a server binds them.
    /// </summary>
    [TestFixture]
    public class TestPortsTests
    {

        #region FreePort_IsNeverAnEphemeralPort()

        [Test]
        public void FreePort_IsNeverAnEphemeralPort()
        {

            // What the operating system hands to anybody who connects or asks for "any port".
            using var ephemeral  = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            ephemeral.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));

            var ports            = Enumerable.Range(0, 50).Select(_ => (Int32) TestPorts.FreePort().ToUInt16()).ToArray();

            Assert.Multiple(() => {
                Assert.That(ports,                                                         Is.All.InRange((Int32) TestPorts.First, (Int32) TestPorts.Last));
                Assert.That(ports,                                                         Is.Unique);
                Assert.That(((System.Net.IPEndPoint) ephemeral.LocalEndPoint!).Port,       Is.GreaterThan((Int32) TestPorts.Last),
                            "the ephemeral range of this machine overlaps the ports of the tests");
            });

        }

        #endregion

        #region TryReserve_APortOfAnotherTestRun_IsRefused()

        [Test]
        public void TryReserve_APortOfAnotherTestRun_IsRefused()
        {

            var port = UnreservedPort();

            // Another process that has chosen the port, but does not listen there yet.
            using (TestPorts.OpenReservation(port, out _))
                Assert.That(TestPorts.TryReserve(port),  Is.False, "reserved elsewhere");

            Assert.That(TestPorts.TryReserve(port),      Is.True,  "the other test run has ended");
            Assert.That(TestPorts.TryReserve(port),      Is.False, "reserved by this test run");

        }

        #endregion

        #region TryReserve_APortInUse_IsRefused(Address)

        [TestCase("127.0.0.1")]
        [TestCase("0.0.0.0")]
        public void TryReserve_APortInUse_IsRefused(String Address)
        {

            var port = UnreservedPort();

            using (var server = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {

                server.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Parse(Address), port));

                // Linux takes a port for used only once somebody listens there. On Windows the
                // bind is enough, and listening on all addresses would make the firewall ask.
                if (!OperatingSystem.IsWindows())
                    server.Listen();

                Assert.That(TestPorts.TryReserve(port),  Is.False, "somebody uses it");
            }

            Assert.That(TestPorts.TryReserve(port),      Is.True,  "a refused port is not kept reserved");

        }

        #endregion

        #region (private) UnreservedPort()

        /// <summary>
        /// A port that nobody uses or has reserved. It is below the range FreePort() chooses
        /// from, so that no other test is handed it meanwhile.
        /// </summary>
        private static UInt16 UnreservedPort()
        {

            for (var port = (UInt16) (TestPorts.First - 1); port > TestPorts.First - 1000; port--)
            {

                using var reservation = TestPorts.OpenReservation(port, out var isNew);

                if (!isNew)
                    continue;

                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) {
                                       ExclusiveAddressUse = true
                                   };

                try
                {
                    socket.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Any, port));
                    return port;
                }
                catch (SocketException)
                { }

            }

            throw new InvalidOperationException("No free TCP port for this test!");

        }

        #endregion

    }

}
