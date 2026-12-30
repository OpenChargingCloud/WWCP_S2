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

using org.GraphDefined.Vanaheimr.Hermod;

#endregion

namespace cloud.charging.open.protocols.S2.Tests
{

    /// <summary>
    /// The TCP ports of the test servers. A test often has to know its port before anything
    /// listens there: the port is part of the URLs a server is made with, or is handed to a
    /// child process. So a port is chosen first and bound later, and nobody else may take it in
    /// between.
    ///
    /// Asking the operating system for "any free port" and letting go of it does not achieve
    /// that: such a port comes from the ephemeral range, from which the system also serves every
    /// outgoing connection of the machine and every other test run, and sooner or later one of
    /// them gets the same port ("Address already in use"). The ports here are therefore below
    /// the ephemeral range, and each one is reserved against other test processes as well.
    /// </summary>
    public static class TestPorts
    {

        #region Data

        /// <summary>
        /// The first port handed out.
        /// </summary>
        public  const           UInt16       First         = 20000;

        /// <summary>
        /// The last port handed out: the ephemeral range starts at 32768 on Linux, and at 49152
        /// on Windows and macOS.
        /// </summary>
        public  const           UInt16       Last          = 32767;

        /// <summary>
        /// How many ports are tried before giving up.
        /// </summary>
        private const           Int32        MaxAttempts   = 1000;

        /// <summary>
        /// The reservations of this process. They are never released, so that a port is handed
        /// out once per test run; they end with the process, however it ends.
        /// </summary>
        private static readonly List<Mutex>  reservations  = [];

        #endregion


        #region FreePort()

        /// <summary>
        /// A free TCP port that is not handed out again while this test run lasts, neither to
        /// this process nor to another one using this class.
        /// </summary>
        public static IPPort FreePort()
        {

            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {

                var port = (UInt16) Random.Shared.Next(First, Last + 1);

                if (TryReserve(port))
                    return IPPort.Parse(port);

            }

            throw new InvalidOperationException($"No free TCP port between {First} and {Last} after {MaxAttempts} attempts!");

        }

        #endregion

        #region (internal) TryReserve(Port)

        /// <summary>
        /// Reserve the given port, unless it is reserved already or somebody uses it.
        /// </summary>
        /// <param name="Port">A TCP port.</param>
        internal static Boolean TryReserve(UInt16 Port)
        {

            Mutex reservation;
            Boolean isNew;

            try
            {
                reservation = OpenReservation(Port, out isNew);
            }
            catch (UnauthorizedAccessException)
            {
                // Reserved by a test run of another user.
                return false;
            }

            if (!isNew || !IsFree(Port))
            {
                reservation.Dispose();
                return false;
            }

            lock (reservations)
                reservations.Add(reservation);

            return true;

        }

        #endregion

        #region (internal) OpenReservation(Port, out IsNew)

        /// <summary>
        /// Open the system-wide mutex that reserves the given port. Only its existence counts,
        /// nobody ever waits for it.
        ///
        /// Its scope is given explicitly, as ports are shared by all users of a machine. The
        /// default of .NET is the current user only, and on Linux that also needs a private
        /// XDG_RUNTIME_DIR, which WSL does not have: every reservation would fail there.
        /// </summary>
        /// <param name="Port">A TCP port.</param>
        /// <param name="IsNew">Whether nobody else had reserved the port.</param>
        internal static Mutex OpenReservation(UInt16 Port, out Boolean IsNew)
            => new (false,
                    $"WWCP_S2-test-port-{Port}",
                    new NamedWaitHandleOptions {
                        CurrentUserOnly    = false,
                        CurrentSessionOnly = false
                    },
                    out IsNew);

        #endregion

        #region (private) IsFree(Port)

        /// <summary>
        /// Whether nobody uses the port on any IPv4 address. An exclusive bind to all addresses
        /// finds more than one to loopback: Windows admits the latter next to a server that
        /// listens on all addresses. The socket never listens, so no firewall asks about it.
        ///
        /// Linux refuses the bind only when somebody listens on the port: .NET binds with
        /// SO_REUSEADDR there. A server between its bind and its listen is therefore not seen,
        /// but when it took its port from here, the reservation covers it.
        /// </summary>
        private static Boolean IsFree(UInt16 Port)
        {

            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) {
                                   ExclusiveAddressUse = true
                               };

            try
            {
                socket.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Any, Port));
                return true;
            }
            catch (SocketException)
            {
                return false;
            }

        }

        #endregion

    }

}
