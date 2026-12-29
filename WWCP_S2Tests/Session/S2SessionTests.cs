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

using Microsoft.Extensions.Time.Testing;

using cloud.charging.open.protocols.S2.Session;

#endregion

namespace cloud.charging.open.protocols.S2.Tests.Session
{

    /// <summary>
    /// CEM and RM sessions connected through the in-memory medium (PLAN.md Phase 3 tests).
    /// </summary>
    [TestFixture]
    public sealed class S2SessionTests
    {

        #region Helpers

        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

        private static (S2Session CEM, S2Session RM, FakeTimeProvider Clock) CreatePair(S2SessionMode Mode = S2SessionMode.S2Connect)
        {

            var (a, b)  = InMemoryS2Medium.CreatePair("CEM", "RM");
            var clock   = new FakeTimeProvider(new DateTimeOffset(2026, 9, 3, 12, 0, 0, TimeSpan.Zero));

            var cem = new S2Session(a, new S2SessionOptions {
                                           Role               = EnergyManagementRole.CEM,
                                           Mode               = Mode,
                                           NegotiatedVersion  = Mode == S2SessionMode.S2Connect ? Version.S2JSONVersion : null
                                       }, clock);

            var rm  = new S2Session(b, new S2SessionOptions {
                                           Role               = EnergyManagementRole.RM,
                                           Mode               = Mode,
                                           NegotiatedVersion  = Mode == S2SessionMode.S2Connect ? Version.S2JSONVersion : null
                                       }, clock);

            return (cem, rm, clock);

        }

        private static ResourceManagerDetails EVChargerDetails()
            => new (Resource_Id.Parse("acme_ev_xxxxxx"),
                    [ new Role(RoleType.EnergyConsumer, Commodity.Electricity) ],
                    Duration.FromMilliseconds(3000),
                    [ ControlType.FillRateBasedControl ],
                    false,
                    [ CommodityQuantity.ElectricPower3PhaseSymmetric ],
                    Name:          "My Electric Vehicle RM",
                    Manufacturer:  "ACME",
                    Model:         "WallBox-b100",
                    SerialNumber:  "123",
                    FirmwareVersion: "v1.0");

        private static FRBC_SystemDescription EVChargerSystemDescription(String ActuatorId = "actuator1")
        {

            var off       = new FRBC_OperationMode(OperationMode_Id.Parse("om1"),
                                                   [ new FRBC_OperationModeElement(new NumberRange(0, 100), new NumberRange(0, 0),
                                                                                   [ new PowerRange(0, 0, CommodityQuantity.ElectricPower3PhaseSymmetric) ]) ],
                                                   false, "Off");

            var charging  = new FRBC_OperationMode(OperationMode_Id.Parse("om2"),
                                                   [ new FRBC_OperationModeElement(new NumberRange(0, 100), new NumberRange(0.00065, 0.0051),
                                                                                   [ new PowerRange(1400, 11000, CommodityQuantity.ElectricPower3PhaseSymmetric) ]) ],
                                                   false, "Charging");

            var actuator  = new FRBC_ActuatorDescription(Actuator_Id.Parse(ActuatorId),
                                                         [ Commodity.Electricity ],
                                                         [ off, charging ],
                                                         [ new Transition(Transition_Id.Parse("transition1"), off.Id, charging.Id, [], [], false, null, Duration.FromMilliseconds(3000)),
                                                           new Transition(Transition_Id.Parse("transition2"), charging.Id, off.Id, [], [], false, null, Duration.FromMilliseconds(3000)) ],
                                                         [],
                                                         "EV charger");

            var storage   = new FRBC_StorageDescription(false, true, false, new NumberRange(0, 100), "Battery SoC", "EV Battery SoC");

            return new FRBC_SystemDescription(new DateTimeOffset(2019, 8, 24, 14, 15, 22, TimeSpan.Zero), [ actuator ], storage);

        }

        private static async Task<T> WaitFor<T>(TaskCompletionSource<T> Source)
            => await Source.Task.WaitAsync(Wait);

        /// <summary>
        /// Poll until the condition holds or <see cref="Wait"/> elapses (then fail). The RM sends its
        /// ReceptionStatus for SelectControlType before it switches the control type (S2Session, step 5
        /// of the receive pipeline), so the CEM's OK does not mean that the RM has switched yet. The
        /// registry of the receiver is updated in the same step, so it needs the same patience.
        /// </summary>
        private static async Task WaitUntil(Func<Boolean> Condition, String Message)
        {

            var deadline = DateTimeOffset.UtcNow + Wait;

            while (!Condition())
            {
                if (DateTimeOffset.UtcNow >= deadline)
                    Assert.Fail(Message);
                await Task.Delay(5);
            }

        }

        #endregion


        #region S2 Connect mode: full FRBC example flow

        [Test]
        [S2C("Examples.EV.FRBC")]
        public async Task S2ConnectMode_FRBCExampleFlow_WorksEndToEnd()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            var detailsReceived      = new TaskCompletionSource<ResourceManagerDetails>();
            var systemReceived       = new TaskCompletionSource<FRBC_SystemDescription>();
            var instructionReceived  = new TaskCompletionSource<FRBC_Instruction>();
            var statusReceived       = new TaskCompletionSource<InstructionStatusUpdate>();

            cem.On<ResourceManagerDetails>((s, m, ct) => { detailsReceived.TrySetResult(m); return Task.FromResult<ReceptionStatusValue?>(null); });
            cem.On<FRBC_SystemDescription>((s, m, ct) => { systemReceived. TrySetResult(m); return Task.FromResult<ReceptionStatusValue?>(null); });
            cem.On<InstructionStatusUpdate>((s, m, ct) => { statusReceived. TrySetResult(m); return Task.FromResult<ReceptionStatusValue?>(null); });
            rm. On<FRBC_Instruction>((s, m, ct) => { instructionReceived.TrySetResult(m); return Task.FromResult<ReceptionStatusValue?>(null); });

            await cem.StartAsync();
            await rm. StartAsync();

            Assert.That(cem.State, Is.EqualTo(S2SessionState.WebSocketConnected));
            Assert.That(rm. State, Is.EqualTo(S2SessionState.WebSocketConnected));

            // RM -> CEM: ResourceManagerDetails
            var outcome = await rm.SendAndAwaitReceptionStatusAsync(EVChargerDetails());
            Assert.That(outcome.IsOK, Is.True, outcome.ReceptionStatus?.DiagnosticLabel);
            Assert.That((await WaitFor(detailsReceived)).ResourceId.ToString(), Is.EqualTo("acme_ev_xxxxxx"));

            // CEM -> RM: SelectControlType FRBC
            outcome = await cem.SendAndAwaitReceptionStatusAsync(new SelectControlType(ControlType.FillRateBasedControl));
            Assert.That(outcome.IsOK,              Is.True, outcome.ReceptionStatus?.DiagnosticLabel);
            Assert.That(cem.State,                 Is.EqualTo(S2SessionState.ControlTypeActivated));
            Assert.That(cem.ActiveControlType,     Is.EqualTo(ControlType.FillRateBasedControl));
            await WaitUntil(() => rm.State == S2SessionState.ControlTypeActivated, "the RM did not activate FRBC.");

            // RM -> CEM: FRBC.SystemDescription
            var system = EVChargerSystemDescription();
            outcome = await rm.SendAndAwaitReceptionStatusAsync(system);
            Assert.That(outcome.IsOK, Is.True, outcome.ReceptionStatus?.DiagnosticLabel);
            Assert.That((await WaitFor(systemReceived)).Actuators, Has.Count.EqualTo(1));
            await WaitUntil(() => cem.Registry.OperationModes.Count == 2, "the CEM did not register the declared operation modes.");

            // CEM -> RM: FRBC.Instruction
            var instruction = new FRBC_Instruction(Instruction_Id.Parse("instruction1"),
                                                   Actuator_Id.Parse("actuator1"),
                                                   OperationMode_Id.Parse("om2"),
                                                   0.5,
                                                   clock.GetUtcNow(),
                                                   false);
            outcome = await cem.SendAndAwaitReceptionStatusAsync(instruction);
            Assert.That(outcome.IsOK, Is.True, outcome.ReceptionStatus?.DiagnosticLabel);
            Assert.That((await WaitFor(instructionReceived)).Id, Is.EqualTo(instruction.Id));
            await WaitUntil(() => rm.Registry.TryGetInstruction(instruction.Id, out _), "the RM did not register the instruction.");
            Assert.That(rm.Registry.TryGetInstruction(instruction.Id, out var state), Is.True);
            Assert.That(state!.Status, Is.EqualTo(InstructionStatus.New));

            // RM -> CEM: InstructionStatusUpdate ACCEPTED
            outcome = await rm.SendAndAwaitReceptionStatusAsync(new InstructionStatusUpdate(instruction.Id, InstructionStatus.Accepted, clock.GetUtcNow()));
            Assert.That(outcome.IsOK, Is.True, outcome.ReceptionStatus?.DiagnosticLabel);
            await WaitFor(statusReceived);
            await WaitUntil(() => cem.Registry.TryGetInstruction(instruction.Id, out state) && state!.Status == InstructionStatus.Accepted,
                            "the CEM did not register the status of the instruction.");

            // An instruction referring to an unknown actuator is INVALID_CONTENT.
            outcome = await cem.SendAndAwaitReceptionStatusAsync(new FRBC_Instruction(Instruction_Id.NewRandom, Actuator_Id.Parse("ghost"), OperationMode_Id.Parse("om2"), 1, clock.GetUtcNow(), false));
            Assert.That(outcome.ReceptionStatus?.Status, Is.EqualTo(ReceptionStatusValue.InvalidContent));

            // RM -> CEM: SessionRequest TERMINATE closes both sides.
            var closed = new TaskCompletionSource<S2CloseReason>();
            cem.OnClosed += (ts, s, reason) => { closed.TrySetResult(reason); return Task.CompletedTask; };
            await rm.SendAsync(new SessionRequest(SessionRequestType.Terminate, "done"));
            await WaitFor(closed);
            Assert.That(cem.State, Is.EqualTo(S2SessionState.Disconnected));

        }

        #endregion

        #region Rules and content checks

        [Test]
        public async Task OutOfStateMessage_IsAnsweredWithInvalidContent_AndNotDispatched()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            var dispatched = false;

            await cem.StartAsync();
            await rm. StartAsync();

            // Sending is refused locally (the CEM knows no control type is active).
            var local = await cem.SendAsync(new FRBC_Instruction(Instruction_Id.NewRandom, Actuator_Id.Parse("actuator1"), OperationMode_Id.Parse("om1"), 1, clock.GetUtcNow(), false));
            Assert.That(local.Status, Is.EqualTo(S2SendStatus.Error));

            // A wrong-direction message injected on the wire is INVALID_CONTENT on the receiver.
            var raw = new SelectControlType(ControlType.NoSelection).ToJSON().ToString();
            var (cemMedium, rmMedium) = InMemoryS2Medium.CreatePair();
            await using var m1 = cemMedium;
            await using var m2 = rmMedium;

            var receiver = new S2Session(rmMedium, new S2SessionOptions { Role = EnergyManagementRole.CEM, NegotiatedVersion = Version.S2JSONVersion });
            await using var receiverDisposal = receiver;
            receiver.On<SelectControlType>((s, m, ct) => { dispatched = true; return Task.FromResult<ReceptionStatusValue?>(null); });
            var answer   = new TaskCompletionSource<String>();
            cemMedium.OnTextReceived += (medium, text, ct) => { answer.TrySetResult(text); return Task.CompletedTask; };
            await receiver.StartAsync();
            await cemMedium.SendAsync(raw);

            var reception = await WaitFor(answer);
            Assert.That(ReceptionStatus.TryParse(S2JSONExtensions.ParseS2JSON(reception), out var status, out var error), Is.True, error);
            Assert.That(status!.Status, Is.EqualTo(ReceptionStatusValue.InvalidContent));
            Assert.That(dispatched,     Is.False);

        }

        [Test]
        public async Task SelectControlType_NotOfferedByTheRM_IsInvalidContent()
        {

            var (cem, rm, _) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            await cem.StartAsync();
            await rm. StartAsync();

            await rm.SendAndAwaitReceptionStatusAsync(EVChargerDetails());   // offers FRBC only

            var outcome = await cem.SendAndAwaitReceptionStatusAsync(new SelectControlType(ControlType.OperationModeBasedControl));
            Assert.That(outcome.ReceptionStatus?.Status, Is.EqualTo(ReceptionStatusValue.InvalidContent));
            Assert.That(rm.State,                        Is.EqualTo(S2SessionState.WebSocketConnected));

        }

        [Test]
        public async Task ControlTypeSwitch_DeactivatesTheOldOne_AndClearsTheRegistry()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            await cem.StartAsync();
            await rm. StartAsync();

            await cem.SendAndAwaitReceptionStatusAsync(new SelectControlType(ControlType.FillRateBasedControl));
            await WaitUntil(() => rm.State == S2SessionState.ControlTypeActivated, "the RM did not activate FRBC.");
            await rm. SendAndAwaitReceptionStatusAsync(EVChargerSystemDescription());
            await WaitUntil(() => cem.Registry.OperationModes.Count > 0, "the CEM did not register the declared operation modes.");

            await cem.SendAndAwaitReceptionStatusAsync(new SelectControlType(ControlType.NoSelection));
            Assert.That(cem.State,                   Is.EqualTo(S2SessionState.WebSocketConnected));
            Assert.That(cem.ActiveControlType,       Is.Null);
            await WaitUntil(() => rm.State == S2SessionState.WebSocketConnected, "the RM did not deactivate FRBC.");
            Assert.That(cem.Registry.OperationModes, Is.Empty);
            Assert.That(rm.Registry.Instructions,    Is.Empty);

            // FRBC messages are now out of state again.
            var outcome = await rm.SendAsync(new FRBC_StorageStatus(42));
            Assert.That(outcome.Status, Is.EqualTo(S2SendStatus.Error));

        }

        #endregion

        #region Pipeline behaviour

        [Test]
        public async Task HandlerMaySendAndAwaitAReceptionStatus_WithoutDeadlock()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            var nested = new TaskCompletionSource<S2SendOutcome>();

            // The CEM reacts to the RM's details by selecting FRBC from inside the handler and awaits the RM's OK.
            cem.On<ResourceManagerDetails>(async (s, m, ct) => {
                nested.TrySetResult(await s.SendAndAwaitReceptionStatusAsync(new SelectControlType(ControlType.FillRateBasedControl), ct));
                return null;
            });

            await cem.StartAsync();
            await rm. StartAsync();

            var outcome = await rm.SendAndAwaitReceptionStatusAsync(EVChargerDetails());
            Assert.That(outcome.IsOK, Is.True);

            var nestedOutcome = await WaitFor(nested);
            Assert.That(nestedOutcome.IsOK,   Is.True, nestedOutcome.ReceptionStatus?.DiagnosticLabel);
            await WaitUntil(() => rm.ActiveControlType == ControlType.FillRateBasedControl, "the RM did not activate FRBC.");

        }

        [Test]
        public async Task Messages_ArriveInOrder_AndEachGetsExactlyOneReceptionStatus()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            var received   = new List<Int32>();
            var allDone    = new TaskCompletionSource<Boolean>();
            var statuses   = new List<ReceptionStatus>();

            cem.On<PowerMeasurement>((s, m, ct) => {
                received.Add((Int32) m.Values[0].Value);
                if (received.Count == 100) allDone.TrySetResult(true);
                return Task.FromResult<ReceptionStatusValue?>(null);
            });

            rm.OnMessageReceived += (ts, s, m, status) => {
                if (m is ReceptionStatus rs) lock (statuses) statuses.Add(rs);
                return Task.CompletedTask;
            };

            await cem.StartAsync();
            await rm. StartAsync();

            var sends = new List<Task<S2SendOutcome>>();
            for (var i = 0; i < 100; i++)
                sends.Add(rm.SendAndAwaitReceptionStatusAsync(new PowerMeasurement(clock.GetUtcNow(), [ new PowerValue(CommodityQuantity.ElectricPowerL1, i) ])));

            var outcomes = await Task.WhenAll(sends).WaitAsync(Wait);
            await WaitFor(allDone);

            Assert.That(outcomes.All(o => o.IsOK),                    Is.True);
            Assert.That(received,                                     Is.EqualTo(Enumerable.Range(0, 100)));
            Assert.That(statuses,                                     Has.Count.EqualTo(100), "exactly one ReceptionStatus per message");
            Assert.That(statuses.Select(s => s.SubjectMessageId).Distinct().Count(), Is.EqualTo(100));
            Assert.That(rm.PendingReceptions,                         Is.EqualTo(0));

        }

        [Test]
        public async Task ReceptionStatusTimeout_IsReported_ButDoesNotCloseByDefault()
        {

            var (a, b)  = InMemoryS2Medium.CreatePair();
            await using var m1 = a;
            await using var m2 = b;
            var clock   = new FakeTimeProvider();

            // The peer never answers: b has no session, it only swallows the text.
            b.OnTextReceived += (medium, text, ct) => Task.CompletedTask;

            var rm = new S2Session(a, new S2SessionOptions { Role = EnergyManagementRole.RM, NegotiatedVersion = Version.S2JSONVersion }, clock);
            await using var rmDisposal = rm;
            await rm.StartAsync();

            var pending = rm.SendAndAwaitReceptionStatusAsync(new PowerMeasurement(clock.GetUtcNow(), [ new PowerValue(CommodityQuantity.ElectricPowerL1, 1) ]));
            await Task.Delay(50);
            Assert.That(pending.IsCompleted,   Is.False);
            Assert.That(rm.PendingReceptions,  Is.EqualTo(1));

            clock.Advance(S2ConnectDefaults.ReceptionStatusTimeout + TimeSpan.FromSeconds(1));

            var outcome = await pending.WaitAsync(Wait);
            Assert.That(outcome.TimedOut,      Is.True);
            Assert.That(rm.State,              Is.EqualTo(S2SessionState.WebSocketConnected));
            Assert.That(rm.PendingReceptions,  Is.EqualTo(0));

        }

        [Test]
        public async Task PermanentError_FromThePeer_ClosesTheSession()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            cem.On<PowerMeasurement>((s, m, ct) => Task.FromResult<ReceptionStatusValue?>(ReceptionStatusValue.PermanentError));

            await cem.StartAsync();
            await rm. StartAsync();

            var outcome = await rm.SendAndAwaitReceptionStatusAsync(new PowerMeasurement(clock.GetUtcNow(), [ new PowerValue(CommodityQuantity.ElectricPowerL1, 1) ]));
            Assert.That(outcome.ReceptionStatus?.Status, Is.EqualTo(ReceptionStatusValue.PermanentError));
            Assert.That(rm.State,                        Is.EqualTo(S2SessionState.Disconnected));

        }

        [Test]
        public async Task HandlerException_IsAnsweredWithPermanentError_AndClosesTheSession()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            cem.On<PowerMeasurement>((s, m, ct) => throw new InvalidOperationException("boom"));

            var closed = new TaskCompletionSource<S2CloseReason>();
            cem.OnClosed += (ts, s, reason) => { closed.TrySetResult(reason); return Task.CompletedTask; };

            await cem.StartAsync();
            await rm. StartAsync();

            var outcome = await rm.SendAndAwaitReceptionStatusAsync(new PowerMeasurement(clock.GetUtcNow(), [ new PowerValue(CommodityQuantity.ElectricPowerL1, 1) ]));
            Assert.That(outcome.ReceptionStatus?.Status, Is.EqualTo(ReceptionStatusValue.PermanentError));

            var reason = await WaitFor(closed);
            Assert.That(reason.Description, Does.Contain("handler"));
            Assert.That(cem.State,          Is.EqualTo(S2SessionState.Disconnected));

        }

        /// <summary>
        /// The peer closes on our PERMANENT_ERROR before we get to it ourselves: the session still
        /// reports the failed handler, not the peer's reaction to it.
        /// </summary>
        [Test]
        public async Task HandlerException_IsTheCloseReason_EvenWhenThePeerClosesFirst()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            cem.On<PowerMeasurement>((s, m, ct) => throw new InvalidOperationException("boom"));

            var closed = new TaskCompletionSource<S2CloseReason>(TaskCreationOptions.RunContinuationsAsynchronously);
            cem.OnClosed += (ts, s, reason) => { closed.TrySetResult(reason); return Task.CompletedTask; };

            // Hold the CEM right after its PERMANENT_ERROR is on the wire, until the RM has closed.
            var peerWasFirst = false;
            cem.OnMessageSent += async (ts, s, message, result) => {
                if (message is ReceptionStatus status && status.Status == ReceptionStatusValue.PermanentError)
                {
                    await WaitFor(closed);
                    Volatile.Write(ref peerWasFirst, true);
                }
            };

            await cem.StartAsync();
            await rm. StartAsync();

            await rm.SendAndAwaitReceptionStatusAsync(new PowerMeasurement(clock.GetUtcNow(), [ new PowerValue(CommodityQuantity.ElectricPowerL1, 1) ]));

            var reason = await WaitFor(closed);
            await WaitUntil(() => Volatile.Read(ref peerWasFirst), "The CEM closed by itself: the test did not produce the order it is about.");

            Assert.That(reason.Description, Is.EqualTo("A handler for 'PowerMeasurement' failed."));
            Assert.That(reason.IsLocal,     Is.True);
            Assert.That(cem.State,          Is.EqualTo(S2SessionState.Disconnected));

        }

        /// <summary>
        /// A handler's own timeout (e.g. of an HTTP request) is an OperationCanceledException too, but
        /// not a cancellation of this session: it is a failed handler like any other. It used to end
        /// the consumer loop, and the session stayed connected without answering anything any more.
        /// </summary>
        [Test]
        public async Task HandlerTimeout_IsAFailedHandler_NotACancelledSession()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            cem.On<PowerMeasurement>((s, m, ct) => throw new TaskCanceledException("The HTTP request timed out."));

            var closed = new TaskCompletionSource<S2CloseReason>(TaskCreationOptions.RunContinuationsAsynchronously);
            cem.OnClosed += (ts, s, reason) => { closed.TrySetResult(reason); return Task.CompletedTask; };

            await cem.StartAsync();
            await rm. StartAsync();

            // The clock is fake, so an unanswered message would never time out by itself.
            var outcome = await rm.SendAndAwaitReceptionStatusAsync(new PowerMeasurement(clock.GetUtcNow(), [ new PowerValue(CommodityQuantity.ElectricPowerL1, 1) ])).WaitAsync(Wait);
            Assert.That(outcome.ReceptionStatus?.Status, Is.EqualTo(ReceptionStatusValue.PermanentError));

            var reason = await WaitFor(closed);
            Assert.That(reason.Description, Is.EqualTo("A handler for 'PowerMeasurement' failed."));
            Assert.That(cem.State,          Is.EqualTo(S2SessionState.Disconnected));

        }

        /// <summary>
        /// The same for a control-type handler: its timeout while being activated closes the session.
        /// </summary>
        [Test]
        public async Task ControlTypeHandlerTimeout_ClosesTheSession()
        {

            var (cem, rm, _) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            rm.RegisterControlType(new TimingOutControlTypeHandler());

            var closed = new TaskCompletionSource<S2CloseReason>(TaskCreationOptions.RunContinuationsAsynchronously);
            rm.OnClosed += (ts, s, reason) => { closed.TrySetResult(reason); return Task.CompletedTask; };

            await cem.StartAsync();
            await rm. StartAsync();

            await cem.SendAsync(new SelectControlType(ControlType.FillRateBasedControl));

            var reason = await WaitFor(closed);
            Assert.That(reason.Description, Does.Contain("SelectControlType"));
            Assert.That(reason.Exception,   Is.InstanceOf<TaskCanceledException>());
            Assert.That(rm.State,           Is.EqualTo(S2SessionState.Disconnected));

        }

        /// <summary>
        /// A handler cancelled because the session closes is no failed handler: nothing is sent, and
        /// the reason stays the one the session was closed with.
        /// </summary>
        [Test]
        public async Task HandlerCancelledByClosingTheSession_IsNotAFailedHandler()
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            var running = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
            cem.On<PowerMeasurement>(async (s, m, ct) => {
                running.TrySetResult(true);
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return null;
            });

            var reasons = new List<S2CloseReason>();
            var sent    = new List<IS2Message>();
            cem.OnClosed      += (ts, s, reason)          => { reasons.Add(reason);  return Task.CompletedTask; };
            cem.OnMessageSent += (ts, s, message, result) => { sent.   Add(message); return Task.CompletedTask; };

            await cem.StartAsync();
            await rm. StartAsync();

            await rm.SendAsync(new PowerMeasurement(clock.GetUtcNow(), [ new PowerValue(CommodityQuantity.ElectricPowerL1, 1) ]));
            await WaitFor(running);

            await cem.CloseAsync(new S2CloseReason("The CEM is shutting down.", true));
            await cem.DisposeAsync();   // waits for the consumer loop

            Assert.That(reasons.Select(reason => reason.Description), Is.EqualTo(new[] { "The CEM is shutting down." }));
            Assert.That(sent,                                         Is.Empty);

        }

        /// <summary>
        /// The peer sends its SessionRequest and closes at once, while an earlier message is still being
        /// processed: the close must not overtake the request.
        /// </summary>
        [TestCase("RECONNECT")]
        [TestCase("TERMINATE")]
        public async Task SessionRequest_IsReported_EvenWhenThePeerClosesRightAfterIt(String Request)
        {

            var (cem, rm, clock) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            var busy = new TaskCompletionSource<Boolean>(TaskCreationOptions.RunContinuationsAsynchronously);
            cem.On<PowerMeasurement>(async (s, m, ct) => {
                busy.TrySetResult(true);
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return null;
            });

            var events = new System.Collections.Concurrent.ConcurrentQueue<String>();
            var closed = new TaskCompletionSource<S2CloseReason>(TaskCreationOptions.RunContinuationsAsynchronously);
            cem.OnSessionRequest += (ts, s, request) => { events.Enqueue("request " + request.Request); return Task.CompletedTask; };
            cem.OnClosed         += (ts, s, reason)  => { events.Enqueue("closed"); closed.TrySetResult(reason); return Task.CompletedTask; };

            await cem.StartAsync();
            await rm. StartAsync();

            await rm.SendAsync(new PowerMeasurement(clock.GetUtcNow(), [ new PowerValue(CommodityQuantity.ElectricPowerL1, 1) ]));
            await WaitFor(busy);

            await rm.SendAsync(new SessionRequest(SessionRequestType.Parse(Request), "maintenance"));
            await rm.CloseAsync(new S2CloseReason("The RM hung up.", true));

            var reason = await WaitFor(closed);
            Assert.That(events,             Is.EqualTo(new[] { "request " + Request, "closed" }));
            Assert.That(reason.Description, Is.EqualTo($"The peer requested {Request}: maintenance"));

        }

        /// <summary>
        /// Whether the receive loop or the closing medium gets to the SessionRequest first is open here:
        /// it is reported exactly once either way, and with the same close reason.
        /// </summary>
        [Test]
        public async Task SessionRequest_IsReportedExactlyOnce_WhoeverIsFaster()
        {

            for (var i = 0; i < 200; i++)
            {

                var (cem, rm, _) = CreatePair();
                await using var cemDisposal = cem;
                await using var rmDisposal  = rm;

                var requests = 0;
                var closed   = new TaskCompletionSource<S2CloseReason>(TaskCreationOptions.RunContinuationsAsynchronously);
                cem.OnSessionRequest += (ts, s, request) => { Interlocked.Increment(ref requests); return Task.CompletedTask; };
                cem.OnClosed         += (ts, s, reason)  => { closed.TrySetResult(reason);         return Task.CompletedTask; };

                await cem.StartAsync();
                await rm. StartAsync();

                await rm.SendAsync(new SessionRequest(SessionRequestType.Terminate, "done"));
                await rm.CloseAsync(new S2CloseReason("The RM hung up.", true));

                var reason = await WaitFor(closed);
                await cem.DisposeAsync();   // waits for the receive loop

                Assert.That(Volatile.Read(ref requests), Is.EqualTo(1), $"round {i}");
                Assert.That(reason.Description,          Is.EqualTo("The peer requested TERMINATE: done"), $"round {i}");

            }

        }

        private sealed class TimingOutControlTypeHandler : IS2ControlTypeHandler
        {

            public ControlType ControlType
                => ControlType.FillRateBasedControl;

            public IDisposable RegisterHandlers(S2Session Session)
                => new CancellationTokenSource();

            public Task ActivateAsync(S2Session Session, CancellationToken CancellationToken)
                => throw new TaskCanceledException("The HTTP request timed out.");

            public Task DeactivateAsync(S2Session Session, CancellationToken CancellationToken)
                => Task.CompletedTask;

        }

        #endregion

        #region Answers faster than the send

        [Test]
        public async Task InstructionStatusUpdate_IsAccepted_EvenBeforeTheSendReturned()
        {

            var (a, b)      = InMemoryS2Medium.CreatePair("CEM", "RM");
            var medium      = new ScriptedMedium(a);
            await using var cem = new S2Session(medium, Options(EnergyManagementRole.CEM));
            await using var rm  = new S2Session(b,      Options(EnergyManagementRole.RM));

            var answered    = new TaskCompletionSource<S2SendOutcome>();
            var updates     = 0;

            cem.On<InstructionStatusUpdate>((s, m, ct) => { Interlocked.Increment(ref updates); return Task.FromResult<ReceptionStatusValue?>(null); });
            rm. On<FRBC_Instruction>(async (s, m, ct) => {
                answered.TrySetResult(await s.SendAndAwaitReceptionStatusAsync(new InstructionStatusUpdate(m.Id, InstructionStatus.Accepted, DateTimeOffset.UtcNow), ct));
                return null;
            });

            await StartWithFRBCAsync(cem, rm);

            // The medium delivers the instruction, but returns to the CEM only after the RM has answered it.
            medium.AfterDelivery = () => WaitFor(answered);

            var instruction  = Instruction("actuator1");
            var outcome      = await cem.SendAndAwaitReceptionStatusAsync(instruction);
            var answer       = await WaitFor(answered);

            Assert.That(outcome.IsOK,             Is.True, outcome.ReceptionStatus?.DiagnosticLabel);
            Assert.That(answer.IsOK,              Is.True, answer. ReceptionStatus?.DiagnosticLabel);
            Assert.That(Volatile.Read(ref updates), Is.EqualTo(1));
            await WaitUntil(() => cem.Registry.TryGetInstruction(instruction.Id, out var state) && state!.Status == InstructionStatus.Accepted,
                            "the CEM lost the status of its instruction.");

        }

        [Test]
        public async Task Instruction_ForANewSystemDescription_IsAccepted_EvenBeforeTheSendReturned()
        {

            var (a, b)      = InMemoryS2Medium.CreatePair("CEM", "RM");
            var medium      = new ScriptedMedium(b);
            await using var cem = new S2Session(a,      Options(EnergyManagementRole.CEM));
            await using var rm  = new S2Session(medium, Options(EnergyManagementRole.RM));

            var answered    = new TaskCompletionSource<S2SendOutcome>();

            await StartWithFRBCAsync(cem, rm);
            Assert.That((await rm.SendAndAwaitReceptionStatusAsync(EVChargerSystemDescription("actuator1"))).IsOK, Is.True);

            // The CEM reacts to the second system description with an instruction for its new actuator.
            cem.On<FRBC_SystemDescription>((s, m, ct) => {
                _ = Task.Run(async () => answered.TrySetResult(await s.SendAndAwaitReceptionStatusAsync(Instruction("actuator2"), ct)), ct);
                return Task.FromResult<ReceptionStatusValue?>(null);
            });

            medium.AfterDelivery = () => WaitFor(answered);

            var outcome  = await rm.SendAndAwaitReceptionStatusAsync(EVChargerSystemDescription("actuator2"));
            var answer   = await WaitFor(answered);

            Assert.That(outcome.IsOK,  Is.True, outcome.ReceptionStatus?.DiagnosticLabel);
            Assert.That(answer.IsOK,   Is.True, answer. ReceptionStatus?.DiagnosticLabel);

        }

        [Test]
        public async Task MessageThatWasNotSent_LeavesNoTraceInTheRegistry([Values] Boolean Throws)
        {

            var (a, b)       = InMemoryS2Medium.CreatePair("CEM", "RM");
            var cemMedium    = new ScriptedMedium(a);
            var rmMedium     = new ScriptedMedium(b);
            await using var cem = new S2Session(cemMedium, Options(EnergyManagementRole.CEM));
            await using var rm  = new S2Session(rmMedium,  Options(EnergyManagementRole.RM));

            await StartWithFRBCAsync(cem, rm);
            var system    = EVChargerSystemDescription("actuator1");
            Assert.That((await rm.SendAndAwaitReceptionStatusAsync(system)).IsOK, Is.True);

            // The same instruction id twice: the first one was sent, the second one was not.
            var sent      = Instruction("actuator1", "sent");
            Assert.That((await cem.SendAndAwaitReceptionStatusAsync(sent)).IsOK, Is.True);

            await WaitUntil(() => cem.Registry.TryGetRevokable(system.RevokableObjectType, system.RevokableObjectId, out _) &&
                                  rm. Registry.TryGetInstruction(sent.Id, out _),
                            "the messages of the peer were not registered.");

            cemMedium.Refuse = rmMedium.Refuse = () => Throws
                                                           ? throw new OperationCanceledException("The send was cancelled.")
                                                           : new S2SendResult(S2SendStatus.Dropped, "backpressure");

            foreach (var (session, message) in new (S2Session, IS2Message)[] {
                                                   (cem, Instruction("actuator1", "sent")),
                                                   (cem, Instruction("actuator1", "never sent")),
                                                   (rm,  EVChargerSystemDescription("actuator2"))
                                               })
            {
                if (Throws)
                    Assert.That(async () => await session.SendAsync(message), NUnit.Framework.Throws.InstanceOf<OperationCanceledException>());
                else
                    Assert.That((await session.SendAsync(message)).Status, Is.EqualTo(S2SendStatus.Dropped));
            }

            Assert.That(cem.Registry.Instructions.Single().Instruction,  Is.SameAs(sent));
            Assert.That(cem.Registry.Revokables.  Single(entry => entry.Direction == S2MessageDirection.Sent).Message,  Is.SameAs(sent));
            Assert.That(rm. Registry.Revokables.  Single(entry => entry.Direction == S2MessageDirection.Sent).Message,  Is.SameAs(system));
            Assert.That(rm. Registry.Actuators,                          Is.EqualTo(new[] { Actuator_Id.Parse("actuator1") }));
            Assert.That(rm. Registry.OperationModes,                     Has.Count.EqualTo(2));

        }

        private static S2SessionOptions Options(EnergyManagementRole Role)
            => new () {
                   Role               = Role,
                   Mode               = S2SessionMode.S2Connect,
                   NegotiatedVersion  = Version.S2JSONVersion
               };

        private static FRBC_Instruction Instruction(String  ActuatorId,
                                                    String  Id   = "instruction1")
            => new (Instruction_Id.Parse(Id),
                    Actuator_Id.Parse(ActuatorId),
                    OperationMode_Id.Parse("om2"),
                    0.5,
                    new DateTimeOffset(2026, 9, 3, 12, 0, 0, TimeSpan.Zero),
                    false);

        private static async Task StartWithFRBCAsync(S2Session  CEM,
                                                     S2Session  RM)
        {

            await CEM.StartAsync();
            await RM. StartAsync();

            Assert.That((await CEM.SendAndAwaitReceptionStatusAsync(new SelectControlType(ControlType.FillRateBasedControl))).IsOK, Is.True);
            await WaitUntil(() => RM.State == S2SessionState.ControlTypeActivated, "the RM did not activate FRBC.");

        }

        /// <summary>
        /// A medium whose next send can be refused, or held back after the message was delivered.
        /// </summary>
        private sealed class ScriptedMedium(IS2Medium Inner) : IS2Medium
        {

            /// <summary>
            /// Awaited once, after the next message was delivered and before its send returns.
            /// </summary>
            public Func<Task>?          AfterDelivery    { get; set; }

            /// <summary>
            /// When set, no message is delivered, and this is the result of every send.
            /// </summary>
            public Func<S2SendResult>?  Refuse           { get; set; }

            public String   Description    => Inner.Description;
            public Boolean  IsConnected    => Inner.IsConnected;

            public event OnS2TextReceivedDelegate? OnTextReceived
            {
                add    => Inner.OnTextReceived += value;
                remove => Inner.OnTextReceived -= value;
            }

            public event OnS2MediumClosedDelegate? OnClosed
            {
                add    => Inner.OnClosed += value;
                remove => Inner.OnClosed -= value;
            }

            public async ValueTask<S2SendResult> SendAsync(String             Text,
                                                           CancellationToken  CancellationToken   = default)
            {

                if (Refuse is not null)
                    return Refuse();

                var afterDelivery  = AfterDelivery;
                AfterDelivery      = null;

                var result = await Inner.SendAsync(Text, CancellationToken);

                if (afterDelivery is not null)
                    await afterDelivery();

                return result;

            }

            public Task CloseAsync(S2CloseReason      Reason,
                                   CancellationToken  CancellationToken   = default)
                => Inner.CloseAsync(Reason, CancellationToken);

            public ValueTask DisposeAsync()
                => Inner.DisposeAsync();

        }

        #endregion

        #region Plain mode handshake

        [Test]
        [S2C("Examples.EV.Handshake")]
        public async Task PlainMode_Handshake_NegotiatesTheVersion_InEitherOrder()
        {

            foreach (var rmFirst in new[] { true, false })
            {

                var (cem, rm, _) = CreatePair(S2SessionMode.Plain);
                await using var cemDisposal = cem;
                await using var rmDisposal  = rm;

                var cemConnected = new TaskCompletionSource<Boolean>();
                var rmConnected  = new TaskCompletionSource<Boolean>();
                cem.OnStateChanged += (ts, s, o, n, a) => { if (n == S2SessionState.WebSocketConnected) cemConnected.TrySetResult(true); return Task.CompletedTask; };
                rm. OnStateChanged += (ts, s, o, n, a) => { if (n == S2SessionState.WebSocketConnected) rmConnected. TrySetResult(true); return Task.CompletedTask; };

                if (rmFirst) { await rm.StartAsync(); await cem.StartAsync(); }
                else         { await cem.StartAsync(); await rm.StartAsync(); }

                await WaitFor(cemConnected);
                await WaitFor(rmConnected);

                Assert.That(cem.NegotiatedVersion, Is.EqualTo(Version.S2JSONVersion), rmFirst ? "RM first" : "CEM first");
                Assert.That(rm.NegotiatedVersion,  Is.EqualTo(Version.S2JSONVersion));

            }

        }

        [Test]
        public async Task PlainMode_LegacyVersion_OfS2Python_IsAccepted()
        {

            var (a, b)  = InMemoryS2Medium.CreatePair();
            await using var m1 = a;
            await using var m2 = b;

            var cem = new S2Session(a, new S2SessionOptions { Role = EnergyManagementRole.CEM, Mode = S2SessionMode.Plain });
            await using var cemDisposal = cem;

            var texts = new List<String>();
            var responseReceived = new TaskCompletionSource<HandshakeResponse>();
            b.OnTextReceived += (medium, text, ct) => {
                lock (texts) texts.Add(text);
                if (S2MessageParser.TryParse(text, null, out var message, out _) && message is HandshakeResponse response)
                    responseReceived.TrySetResult(response);
                return Task.CompletedTask;
            };

            await cem.StartAsync();

            // An s2-python RM announces only the pre-release version string.
            await b.SendAsync(new Handshake(EnergyManagementRole.RM, [ "0.0.2-beta" ]).ToJSON().ToString());

            var response = await WaitFor(responseReceived);
            Assert.That(response.SelectedProtocolVersion, Is.EqualTo("0.0.2-beta"));
            Assert.That(cem.NegotiatedVersion,            Is.EqualTo("0.0.2-beta"));
            Assert.That(cem.State,                        Is.EqualTo(S2SessionState.WebSocketConnected));

            // The RM's Handshake was acknowledged with OK before the HandshakeResponse was sent.
            var kinds = texts.Select(t => S2MessageParser.TryParse(t, null, out var m, out _) ? m.MessageType : "?").ToList();
            Assert.That(kinds.IndexOf("ReceptionStatus"),   Is.LessThan(kinds.IndexOf("HandshakeResponse")));

        }

        [Test]
        public async Task PlainMode_NoCommonVersion_TerminatesTheSession()
        {

            var (a, b)  = InMemoryS2Medium.CreatePair();
            await using var m1 = a;
            await using var m2 = b;

            var cem = new S2Session(a, new S2SessionOptions { Role = EnergyManagementRole.CEM, Mode = S2SessionMode.Plain, SupportedVersions = [ "v1.0.0" ] });
            await using var cemDisposal = cem;

            var terminate = new TaskCompletionSource<SessionRequest>();
            var closed    = new TaskCompletionSource<S2CloseReason>();
            b.OnTextReceived += (medium, text, ct) => {
                if (S2MessageParser.TryParse(text, null, out var message, out _) && message is SessionRequest request)
                    terminate.TrySetResult(request);
                return Task.CompletedTask;
            };
            cem.OnClosed += (ts, s, reason) => { closed.TrySetResult(reason); return Task.CompletedTask; };

            await cem.StartAsync();
            await b.SendAsync(new Handshake(EnergyManagementRole.RM, [ "9.9.9" ]).ToJSON().ToString());

            var request = await WaitFor(terminate);
            Assert.That(request.Request, Is.EqualTo(SessionRequestType.Terminate));

            await WaitFor(closed);
            Assert.That(cem.State, Is.EqualTo(S2SessionState.Disconnected));

        }

        /// <summary>
        /// The RM closes on our SessionRequest TERMINATE before we get to it ourselves: the session
        /// still reports the missing common version.
        /// </summary>
        [Test]
        public async Task PlainMode_NoCommonVersion_IsTheCloseReason_EvenWhenThePeerClosesFirst()
        {

            var (a, b)  = InMemoryS2Medium.CreatePair();
            await using var m1 = a;
            await using var m2 = b;

            var cem = new S2Session(a, new S2SessionOptions { Role = EnergyManagementRole.CEM, Mode = S2SessionMode.Plain, SupportedVersions = [ "v1.0.0" ] });
            await using var cemDisposal = cem;

            var closed = new TaskCompletionSource<S2CloseReason>(TaskCreationOptions.RunContinuationsAsynchronously);
            cem.OnClosed += (ts, s, reason) => { closed.TrySetResult(reason); return Task.CompletedTask; };

            // The peer closes while the CEM is held right after its SessionRequest is on the wire.
            var peerWasFirst = false;
            cem.OnMessageSent += async (ts, s, message, result) => {
                if (message is SessionRequest)
                {
                    await b.CloseAsync(new S2CloseReason("The RM hung up.", true));
                    await WaitFor(closed);
                    Volatile.Write(ref peerWasFirst, true);
                }
            };

            await cem.StartAsync();
            await b.SendAsync(new Handshake(EnergyManagementRole.RM, [ "9.9.9" ]).ToJSON().ToString());

            var reason = await WaitFor(closed);
            await WaitUntil(() => Volatile.Read(ref peerWasFirst), "The CEM closed by itself: the test did not produce the order it is about.");

            Assert.That(reason.Description, Is.EqualTo("No common S2 JSON version."));
            Assert.That(reason.IsLocal,     Is.True);
            Assert.That(cem.State,          Is.EqualTo(S2SessionState.Disconnected));

        }

        [Test]
        public async Task PlainMode_MessagesReceivedBeforeStart_AreProcessedAfterStart()
        {

            var (a, b)  = InMemoryS2Medium.CreatePair();
            await using var m1 = a;
            await using var m2 = b;

            var cem = new S2Session(a, new S2SessionOptions { Role = EnergyManagementRole.CEM, Mode = S2SessionMode.Plain });
            await using var cemDisposal = cem;

            var responseReceived = new TaskCompletionSource<HandshakeResponse>();
            b.OnTextReceived += (medium, text, ct) => {
                if (S2MessageParser.TryParse(text, null, out var message, out _) && message is HandshakeResponse response)
                    responseReceived.TrySetResult(response);
                return Task.CompletedTask;
            };

            // An s2-python RM sends its Handshake as soon as the socket is open, possibly before StartAsync ran.
            await b.SendAsync(new Handshake(EnergyManagementRole.RM, [ Version.S2JSONVersion ]).ToJSON().ToString());
            await Task.Delay(50);

            await cem.StartAsync();

            var response = await WaitFor(responseReceived);
            Assert.That(response.SelectedProtocolVersion, Is.EqualTo(Version.S2JSONVersion));
            Assert.That(cem.State,                        Is.EqualTo(S2SessionState.WebSocketConnected));

        }

        #endregion

        #region Reception-status and content rules

        [Test]
        [S2C("Rules.ReceptionStatus.NeverAcknowledged")]
        public async Task MalformedReceptionStatus_IsNeverAnswered()
        {

            var (a, b)  = InMemoryS2Medium.CreatePair();
            await using var m1 = a;
            await using var m2 = b;

            var session = new S2Session(a, new S2SessionOptions { Role = EnergyManagementRole.CEM, NegotiatedVersion = Version.S2JSONVersion });
            await using var sessionDisposal = session;

            var received = new List<String>();
            b.OnTextReceived += (medium, text, ct) => { lock (received) received.Add(text); return Task.CompletedTask; };

            await session.StartAsync();

            await b.SendAsync("""{ "message_type": "ReceptionStatus", "status": "OK" }""");
            await b.SendAsync("""{ "message_type": "SelectControlType", "message_id": "9a8d2f1c-0000-4000-8000-000000000001" }""");

            // The malformed SelectControlType (wrong direction anyway, but first of all not parseable) is answered, the malformed ReceptionStatus is not.
            await Task.Delay(200);

            lock (received)
            {
                Assert.That(received, Has.Count.EqualTo(1));
                Assert.That(ReceptionStatus.TryParse(S2JSONExtensions.ParseS2JSON(received[0]), out var status, out _), Is.True);
                Assert.That(status!.Status,                      Is.EqualTo(ReceptionStatusValue.InvalidMessage));
                Assert.That(status.SubjectMessageId.ToString(),  Is.EqualTo("9a8d2f1c-0000-4000-8000-000000000001"));
            }

        }

        [Test]
        [S2C("Rules.ResourceManagerDetails.CurrencyRequiredWithCosts")]
        public async Task SystemDescriptionWithCosts_RequiresACurrency_InTheResourceManagerDetails()
        {

            var (cem, rm, _) = CreatePair();
            await using var cemDisposal = cem;
            await using var rmDisposal  = rm;

            await cem.StartAsync();
            await rm. StartAsync();

            await rm. SendAndAwaitReceptionStatusAsync(EVChargerDetails());   // declares no currency
            await cem.SendAndAwaitReceptionStatusAsync(new SelectControlType(ControlType.FillRateBasedControl));
            await WaitUntil(() => rm.State == S2SessionState.ControlTypeActivated, "the RM did not activate FRBC.");

            var withCosts = new FRBC_OperationMode(OperationMode_Id.Parse("om1"),
                                                   [ new FRBC_OperationModeElement(new NumberRange(0, 100), new NumberRange(0, 0),
                                                                                   [ new PowerRange(0, 0, CommodityQuantity.ElectricPower3PhaseSymmetric) ],
                                                                                   new NumberRange(0.001, 0.002)) ],
                                                   false);

            var actuator  = new FRBC_ActuatorDescription(Actuator_Id.Parse("actuator1"), [ Commodity.Electricity ], [ withCosts ], [], []);
            var storage   = new FRBC_StorageDescription(false, false, false, new NumberRange(0, 100));
            var system    = new FRBC_SystemDescription(new DateTimeOffset(2019, 8, 24, 14, 15, 22, TimeSpan.Zero), [ actuator ], storage);

            var outcome = await rm.SendAndAwaitReceptionStatusAsync(system);
            Assert.That(outcome.ReceptionStatus?.Status,          Is.EqualTo(ReceptionStatusValue.InvalidContent));
            Assert.That(outcome.ReceptionStatus?.DiagnosticLabel, Does.Contain("currency"));

        }

        #endregion

    }

}
