/* Online video consultation room: SignalR signaling over /hubs/video + browser-to-browser WebRTC (demo).
   Audio and video never pass through the server; only session descriptions and ICE candidates are relayed. */
(function () {
    'use strict';

    document.addEventListener('DOMContentLoaded', function () {
        var root = document.querySelector('[data-video-room]');
        if (!root) return;

        var appointmentId = parseInt(root.dataset.appointmentId || '0', 10);
        var backUrl = root.dataset.backUrl || '/';
        var hubUrl = root.dataset.hubUrl || '/hubs/video';
        var selfRole = root.dataset.selfRole || '';
        var otherName = root.dataset.otherName || 'the other participant';

        var statusEl = document.getElementById('call-status');
        var warningEl = document.getElementById('call-warning');
        var remoteEmptyEl = document.getElementById('remote-empty');
        var emptyTitleEl = document.getElementById('call-empty-title');
        var emptyTextEl = document.getElementById('call-empty-text');
        var remoteGridEl = document.getElementById('remote-grid');
        var localVideoEl = document.getElementById('local-video');
        var localPlaceholderEl = document.getElementById('local-placeholder');
        var localTileEl = document.getElementById('local-tile');
        var micBtn = document.getElementById('btn-mic');
        var camBtn = document.getElementById('btn-cam');
        var fullscreenBtn = document.getElementById('btn-fullscreen');
        var callRoomEl = document.getElementById('call-room');
        var leaveBtn = document.getElementById('btn-leave');
        var waitingListEl = document.getElementById('waiting-list');
        var waitingEmptyEl = document.getElementById('waiting-empty');
        var waitingCountEl = document.getElementById('waiting-count');

        var connection = null;
        var myId = '';
        var localStream = null;
        var hasMedia = false;
        var micEnabled = true;
        var camEnabled = true;
        var peers = {};        // connectionId -> { id, pc, tile, video, placeholder, makingOffer }
        var peerNames = {};    // connectionId -> display name
        var pendingIce = {};   // connectionId -> [candidate] waiting for the remote description
        var leaving = false;
        var admitted = selfRole === 'Doctor'; // the doctor hosts the room; a patient waits for admission
        var doctorInRoom = selfRole === 'Doctor';
        var waiting = [];      // doctor view: patients currently in the waiting room

        var rtcConfig = { iceServers: [{ urls: 'stun:stun.l.google.com:19302' }] };

        function setStatus(text, tone) {
            if (!statusEl) return;
            statusEl.textContent = text;
            statusEl.className = 'call-status' + (tone ? ' is-' + tone : '');
        }

        function setWarning(text) {
            if (!warningEl) return;
            if (text) {
                warningEl.textContent = text;
                warningEl.hidden = false;
            } else {
                warningEl.textContent = '';
                warningEl.hidden = true;
            }
        }

        function normalizeParticipant(p) {
            if (!p) return null;
            var id = p.connectionId || p.ConnectionId;
            if (!id) return null;
            return { connectionId: id, displayName: p.displayName || p.DisplayName || 'Participant', role: p.role || p.Role || '' };
        }

        function toParticipantList(raw) {
            if (!raw) return [];
            var list = Array.isArray(raw) ? raw : [raw];
            return list.map(normalizeParticipant).filter(Boolean);
        }

        function initialsOf(name) {
            var clean = String(name || '').replace(/^Dr\.\s*/i, '').trim();
            var parts = clean.split(/\s+/).filter(Boolean);
            if (!parts.length) return '?';
            return ((parts[0][0] || '') + (parts[1] ? parts[1][0] : '')).toUpperCase();
        }

        function setEmptyCopy(title, text) {
            if (emptyTitleEl && title) emptyTitleEl.textContent = title;
            if (emptyTextEl && text) emptyTextEl.textContent = text;
        }

        function updateEmptyCopy() {
            if (selfRole === 'Doctor') {
                if (waiting.length > 0) {
                    setEmptyCopy('Patient waiting in the waiting room',
                        'Admit ' + waiting[0].displayName + ' to start the video consultation.');
                } else {
                    setEmptyCopy('Waiting for ' + otherName + ' to join…',
                        'When the patient enters the waiting room, admit them to start the call.');
                }
                return;
            }
            if (!admitted) {
                setEmptyCopy('You are in the waiting room',
                    doctorInRoom
                        ? 'The doctor is in the room. Waiting to be admitted…'
                        : 'The doctor will admit you to the video consultation when ready. Keep this page open.');
            } else if (Object.keys(peers).length === 0) {
                setEmptyCopy('Waiting for ' + otherName + ' to join…',
                    'The call starts automatically when the doctor is ready.');
            }
        }

        function updateEmptyState() {
            if (!remoteEmptyEl) return;
            var none = Object.keys(peers).length === 0;
            if (none) updateEmptyCopy();
            remoteEmptyEl.hidden = !none;
        }

        function renderWaiting(rawList) {
            waiting = toParticipantList(rawList);
            if (!waitingListEl) return;
            if (waitingCountEl) waitingCountEl.textContent = String(waiting.length);
            if (waitingEmptyEl) waitingEmptyEl.hidden = waiting.length > 0;

            waitingListEl.replaceChildren();
            waiting.forEach(function (p) {
                var item = document.createElement('li');
                item.className = 'call-waiting-item';
                item.setAttribute('data-waiting-id', p.connectionId);

                var avatar = document.createElement('span');
                avatar.className = 'call-waiting-avatar';
                avatar.setAttribute('aria-hidden', 'true');
                avatar.textContent = initialsOf(p.displayName);

                var meta = document.createElement('div');
                meta.className = 'call-waiting-meta';
                var name = document.createElement('b');
                name.textContent = p.displayName;
                var note = document.createElement('small');
                note.textContent = 'Waiting to be admitted';
                meta.appendChild(name);
                meta.appendChild(note);

                var btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'btn blue sm call-waiting-admit';
                btn.textContent = 'Admit';
                btn.setAttribute('aria-label', 'Admit ' + p.displayName + ' to the video call');
                btn.addEventListener('click', function () { admitParticipant(p.connectionId, btn); });

                item.appendChild(avatar);
                item.appendChild(meta);
                item.appendChild(btn);
                waitingListEl.appendChild(item);
            });

            if (selfRole === 'Doctor' && Object.keys(peers).length === 0) updateEmptyCopy();
        }

        async function admitParticipant(targetId, btn) {
            if (!connection || !admitted || selfRole !== 'Doctor') return;
            if (btn) {
                btn.disabled = true;
                btn.textContent = 'Admitting…';
            }
            try {
                await connection.invoke('AdmitParticipant', appointmentId, targetId);
                // The server sends WaitingUpdated and PeerJoined; those events refresh the list and start the call.
            } catch (err) {
                setWarning(err && err.message ? String(err.message) : 'Could not admit the patient. Try again.');
                if (btn) {
                    btn.disabled = false;
                    btn.textContent = 'Admit';
                }
            }
        }

        function setDoctorIdleStatus() {
            if (selfRole !== 'Doctor' || Object.keys(peers).length > 0) return;
            if (waiting.length > 0) setStatus('Patient waiting in the waiting room', 'warn');
            else setStatus('Waiting for ' + otherName + ' to join…', '');
        }

        function hasAudio() { return !!(localStream && localStream.getAudioTracks().length); }
        function hasVideo() { return !!(localStream && localStream.getVideoTracks().length); }

        function updateControls() {
            if (micBtn) {
                micBtn.disabled = !hasAudio();
                micBtn.textContent = micEnabled ? 'Mute microphone' : 'Unmute microphone';
                micBtn.setAttribute('aria-pressed', micEnabled ? 'true' : 'false');
            }
            if (camBtn) {
                camBtn.disabled = !hasVideo();
                camBtn.textContent = camEnabled ? 'Turn camera off' : 'Turn camera on';
                camBtn.setAttribute('aria-pressed', camEnabled ? 'true' : 'false');
            }
        }

        function attachLocalPreview() {
            if (!localVideoEl || !localStream) return;
            if (localStream.getVideoTracks().length) {
                localVideoEl.srcObject = localStream;
                localVideoEl.hidden = false;
                if (localPlaceholderEl) localPlaceholderEl.hidden = true;
            } else if (localStream.getAudioTracks().length) {
                localVideoEl.hidden = true;
                if (localPlaceholderEl) {
                    localPlaceholderEl.hidden = false;
                    localPlaceholderEl.innerHTML = '<b>Audio only</b><small class="muted">Camera not available</small>';
                }
            }
        }

        async function startLocalMedia() {
            if (!navigator.mediaDevices || typeof navigator.mediaDevices.getUserMedia !== 'function') {
                setWarning('Camera and microphone access is not available in this browser or page (it needs HTTPS or localhost). You can still join to watch and listen.');
                updateControls();
                return;
            }
            try {
                localStream = await navigator.mediaDevices.getUserMedia({ video: true, audio: true });
                hasMedia = true;
            } catch (err) {
                var name = err && err.name;
                if (name === 'NotAllowedError' || name === 'SecurityError') {
                    setWarning('Camera and microphone permission was denied. You can still join to watch and listen. Allow access in the browser and refresh to share your camera.');
                } else if (name === 'NotFoundError' || name === 'OverconstrainedError') {
                    try {
                        localStream = await navigator.mediaDevices.getUserMedia({ audio: true });
                        hasMedia = true;
                        setWarning('No camera was found. You are joining with audio only.');
                    } catch (audioErr) {
                        setWarning('No camera or microphone was found. You can still join to watch and listen.');
                    }
                } else {
                    setWarning('Camera or microphone could not be started. You can still join to watch and listen.');
                }
            }
            if (hasMedia) attachLocalPreview();
            updateControls();
        }

        function closePeer(peerId) {
            var peer = peers[peerId];
            if (!peer) return;
            try { if (peer.pc) peer.pc.close(); } catch (e) { /* ignore */ }
            if (peer.tile && peer.tile.parentNode) peer.tile.parentNode.removeChild(peer.tile);
            delete peers[peerId];
            delete pendingIce[peerId];
            updateEmptyState();
        }

        function flushIce(peer) {
            var list = pendingIce[peer.id];
            if (!list || !list.length || !peer.pc || !peer.pc.remoteDescription) return;
            delete pendingIce[peer.id];
            list.forEach(function (candidate) {
                peer.pc.addIceCandidate(candidate).catch(function () { /* ignore */ });
            });
        }

        function addRemoteTile(displayName) {
            var tile = document.createElement('div');
            tile.className = 'call-tile remote';
            var video = document.createElement('video');
            video.autoplay = true;
            video.playsInline = true;
            video.setAttribute('playsinline', '');
            video.hidden = true;
            var placeholder = document.createElement('div');
            placeholder.className = 'call-tile-wait';
            placeholder.textContent = 'Connecting video…';
            var label = document.createElement('span');
            label.className = 'call-label';
            label.textContent = displayName || 'Participant';
            tile.appendChild(video);
            tile.appendChild(placeholder);
            tile.appendChild(label);
            remoteGridEl.appendChild(tile);
            return { tile: tile, video: video, placeholder: placeholder };
        }

        function createPeer(peerId, displayName, isInitiator) {
            if (peers[peerId]) return peers[peerId];
            var parts = addRemoteTile(displayName || peerNames[peerId]);
            var peer = { id: peerId, pc: null, tile: parts.tile, video: parts.video, placeholder: parts.placeholder, makingOffer: false };
            peers[peerId] = peer;

            var pc = new RTCPeerConnection(rtcConfig);
            peer.pc = pc;

            if (localStream && localStream.getTracks().length) {
                localStream.getTracks().forEach(function (track) { pc.addTrack(track, localStream); });
            } else if (isInitiator) {
                // Joining without a camera/microphone: still ask the other side to send audio and video.
                try { pc.addTransceiver('audio', { direction: 'recvonly' }); } catch (e) { /* ignore */ }
                try { pc.addTransceiver('video', { direction: 'recvonly' }); } catch (e) { /* ignore */ }
            }

            pc.onicecandidate = function (event) {
                if (event.candidate && connection) {
                    connection.invoke('SendIceCandidate', appointmentId, peerId, JSON.stringify(event.candidate)).catch(function () { /* ignore */ });
                }
            };

            pc.ontrack = function (event) {
                var stream = event.streams && event.streams[0];
                if (!stream) {
                    stream = peer.video.srcObject instanceof MediaStream ? peer.video.srcObject : new MediaStream();
                    stream.addTrack(event.track);
                }
                peer.video.srcObject = stream;
                peer.video.hidden = false;
                peer.placeholder.hidden = true;
                var play = peer.video.play();
                if (play && play.catch) play.catch(function () { /* autoplay may need a click */ });
            };

            pc.onconnectionstatechange = function () {
                if (pc.connectionState === 'connected') {
                    setStatus('Connected', 'ok');
                } else if (pc.connectionState === 'disconnected') {
                    setStatus('Reconnecting…', 'warn');
                } else if (pc.connectionState === 'failed') {
                    setStatus('Connection failed', 'err');
                    setWarning('The video connection failed. Your network may block direct peer-to-peer connections.');
                }
            };

            updateEmptyState();
            flushIce(peer);
            return peer;
        }

        async function makeOffer(peerId, displayName) {
            if (!connection || !connection.connectionId) return;
            var peer = createPeer(peerId, displayName, true);
            if (peer.makingOffer) return;
            peer.makingOffer = true;
            try {
                var offer = await peer.pc.createOffer();
                await peer.pc.setLocalDescription(offer);
                await connection.invoke('SendOffer', appointmentId, peerId, offer.sdp);
            } catch (err) {
                setWarning('Could not start the video connection. Try refreshing the page.');
            } finally {
                peer.makingOffer = false;
            }
        }

        async function handleOffer(fromId, sdp) {
            try {
                var peer = createPeer(fromId, peerNames[fromId], false);
                await peer.pc.setRemoteDescription({ type: 'offer', sdp: sdp });
                flushIce(peer);
                var answer = await peer.pc.createAnswer();
                await peer.pc.setLocalDescription(answer);
                await connection.invoke('SendAnswer', appointmentId, fromId, answer.sdp);
            } catch (err) {
                setWarning('Could not answer the video call. Try refreshing the page.');
            }
        }

        async function handleAnswer(fromId, sdp) {
            var peer = peers[fromId];
            if (!peer) return;
            try {
                await peer.pc.setRemoteDescription({ type: 'answer', sdp: sdp });
                flushIce(peer);
            } catch (err) {
                setWarning('Could not finish connecting the video call. Try refreshing the page.');
            }
        }

        function handleIce(fromId, candidateJson) {
            var candidate;
            try { candidate = JSON.parse(candidateJson); } catch (e) { return; }
            if (!candidate) return;
            var peer = peers[fromId];
            if (peer && peer.pc && peer.pc.remoteDescription) {
                peer.pc.addIceCandidate(candidate).catch(function () { /* ignore */ });
            } else {
                (pendingIce[fromId] = pendingIce[fromId] || []).push(candidate);
            }
        }

        async function onPeerJoined(raw) {
            var participant = normalizeParticipant(raw);
            if (!participant || participant.connectionId === myId) return;
            peerNames[participant.connectionId] = participant.displayName;
            if (!admitted) return; // waiting patients only connect after being admitted
            // Deterministic initiator: only the connection with the smaller id creates the offer.
            if (myId && myId < participant.connectionId) {
                await makeOffer(participant.connectionId, participant.displayName);
            } else {
                setStatus('Connecting…', 'warn');
            }
        }

        async function onAdmitted(rawPeers) {
            admitted = true;
            doctorInRoom = true;
            waiting = [];
            renderWaiting([]);
            var peerList = toParticipantList(rawPeers).filter(function (p) { return p.connectionId !== myId; });
            if (!peerList.length) {
                updateEmptyCopy();
                updateEmptyState();
                setStatus('Waiting for ' + otherName + ' to join…', '');
                return;
            }
            setEmptyCopy('Connecting video…', 'Setting up the secure connection.');
            setStatus('Connecting…', 'warn');
            await registerExisting(peerList);
        }

        function onDoctorJoined(raw) {
            var participant = normalizeParticipant(raw);
            if (participant) peerNames[participant.connectionId] = participant.displayName;
            doctorInRoom = true;
            if (!admitted) {
                updateEmptyCopy();
                setStatus('Waiting to be admitted…', 'warn');
            }
        }

        function onDoctorLeft() {
            doctorInRoom = false;
            if (!admitted) {
                updateEmptyCopy();
                setStatus('In the waiting room', 'warn');
            }
        }

        function onWaitingUpdated(rawList) {
            renderWaiting(rawList);
            if (selfRole === 'Doctor' && Object.keys(peers).length === 0) {
                updateEmptyCopy();
                setDoctorIdleStatus();
            }
        }

        function onPeerLeft(peerId) {
            closePeer(peerId);
            if (selfRole === 'Doctor') {
                if (Object.keys(peers).length === 0) {
                    updateEmptyCopy();
                    setDoctorIdleStatus();
                } else {
                    setStatus('Connected', 'ok');
                }
                return;
            }
            if (Object.keys(peers).length === 0) {
                updateEmptyCopy();
                setStatus(admitted ? 'Waiting for ' + otherName + ' to join…' : 'In the waiting room', admitted ? '' : 'warn');
            } else {
                setStatus('Connected', 'ok');
            }
        }

        function setEnabledTracks(kind, enabled) {
            if (!localStream) return;
            localStream.getTracks().forEach(function (track) {
                if (track.kind === kind) track.enabled = enabled;
            });
        }

        if (micBtn) {
            micBtn.addEventListener('click', function () {
                if (!hasAudio()) return;
                micEnabled = !micEnabled;
                setEnabledTracks('audio', micEnabled);
                updateControls();
            });
        }

        if (camBtn) {
            camBtn.addEventListener('click', function () {
                if (!hasVideo()) return;
                camEnabled = !camEnabled;
                setEnabledTracks('video', camEnabled);
                if (localTileEl) localTileEl.classList.toggle('is-cam-off', !camEnabled);
                updateControls();
            });
        }

        /* ---- Full screen: native Fullscreen API on the stage+controls, CSS overlay fallback ---- */
        var cssFullscreen = false;   // true only when the CSS fallback is in use (no native Fullscreen API)

        function nativeFullscreenElement() {
            return document.fullscreenElement || document.webkitFullscreenElement || null;
        }

        function isFullscreenCall() {
            return nativeFullscreenElement() === callRoomEl || cssFullscreen;
        }

        function syncFullscreenUi() {
            if (!callRoomEl || !fullscreenBtn) return;
            var nativeEl = nativeFullscreenElement();
            if (nativeEl === callRoomEl) {
                cssFullscreen = false;
                callRoomEl.classList.add('is-fullscreen');
            } else if (nativeEl || !cssFullscreen) {
                // Native fullscreen ended (Esc, browser button, or another element): clear the class.
                cssFullscreen = false;
                callRoomEl.classList.remove('is-fullscreen');
            }
            var active = isFullscreenCall();
            fullscreenBtn.textContent = active ? 'Exit full screen' : 'Full screen';
            fullscreenBtn.setAttribute('aria-pressed', active ? 'true' : 'false');
        }

        async function toggleFullscreen() {
            if (!callRoomEl) return;
            try {
                if (nativeFullscreenElement()) {
                    if (document.exitFullscreen) await document.exitFullscreen();
                    else if (document.webkitExitFullscreen) document.webkitExitFullscreen();
                } else if (cssFullscreen) {
                    cssFullscreen = false;
                } else if (callRoomEl.requestFullscreen) {
                    await callRoomEl.requestFullscreen();
                } else if (callRoomEl.webkitRequestFullscreen) {
                    callRoomEl.webkitRequestFullscreen();
                } else {
                    // No native API (some mobile browsers): fill the window with CSS instead.
                    cssFullscreen = true;
                }
            } catch (err) {
                // Native fullscreen was refused or interrupted: use the CSS full-window view instead.
                cssFullscreen = true;
            }
            if (cssFullscreen) callRoomEl.classList.add('is-fullscreen');
            else if (nativeFullscreenElement() !== callRoomEl) callRoomEl.classList.remove('is-fullscreen');
            syncFullscreenUi();
        }

        if (fullscreenBtn) fullscreenBtn.addEventListener('click', function () { toggleFullscreen(); });
        document.addEventListener('fullscreenchange', syncFullscreenUi);
        document.addEventListener('webkitfullscreenchange', syncFullscreenUi);
        document.addEventListener('keydown', function (event) {
            if (event.key === 'Escape' && cssFullscreen && !nativeFullscreenElement()) {
                cssFullscreen = false;
                syncFullscreenUi();
            }
        });

        function cleanup(redirect) {
            leaving = true;
            Object.keys(peers).forEach(function (id) {
                try { peers[id].pc.close(); } catch (e) { /* ignore */ }
            });
            peers = {};
            if (localStream) {
                localStream.getTracks().forEach(function (track) { try { track.stop(); } catch (e) { /* ignore */ } });
                localStream = null;
            }
            if (connection) {
                try { connection.stop(); } catch (e) { /* ignore */ }
            }
            if (redirect) window.location.href = backUrl;
        }

        if (leaveBtn) {
            leaveBtn.addEventListener('click', function (event) {
                event.preventDefault();
                cleanup(true);
            });
        }
        window.addEventListener('beforeunload', function () { if (!leaving) cleanup(false); });

        async function registerExisting(list) {
            if (!admitted || !list || !list.length) return;
            for (var i = 0; i < list.length; i++) {
                var p = normalizeParticipant(list[i]);
                if (!p || p.connectionId === myId) continue;
                peerNames[p.connectionId] = p.displayName;
                if (myId < p.connectionId) {
                    await makeOffer(p.connectionId, p.displayName);
                }
            }
        }

        async function handleJoinSnapshot(snapshot) {
            snapshot = snapshot || {};
            admitted = !!snapshot.admitted;
            doctorInRoom = !!snapshot.doctorInRoom;
            var peerList = toParticipantList(snapshot.peers).filter(function (p) { return p.connectionId !== myId; });
            if (selfRole === 'Doctor') renderWaiting(snapshot.waiting || []);

            if (admitted) {
                if (peerList.length) {
                    setEmptyCopy('Connecting video…', 'Setting up the secure connection.');
                    setStatus('Connecting…', 'warn');
                    await registerExisting(peerList);
                } else if (selfRole === 'Doctor') {
                    updateEmptyCopy();
                    updateEmptyState();
                    setDoctorIdleStatus();
                } else {
                    updateEmptyCopy();
                    updateEmptyState();
                    setStatus('Waiting for ' + otherName + ' to join…', '');
                }
            } else {
                updateEmptyCopy();
                updateEmptyState();
                setStatus(doctorInRoom ? 'Waiting to be admitted…' : 'In the waiting room', 'warn');
            }
        }

        async function connect() {
            if (!window.signalR) {
                setStatus('Unavailable', 'err');
                setWarning('The live call library could not be loaded. Check your internet connection and refresh the page.');
                if (micBtn) micBtn.disabled = true;
                if (camBtn) camBtn.disabled = true;
                return;
            }

            setStatus('Starting camera…', '');
            await startLocalMedia();

            connection = new signalR.HubConnectionBuilder()
                .withUrl(hubUrl)
                .withAutomaticReconnect()
                .build();

            connection.on('PeerJoined', function (p) { onPeerJoined(p); });
            connection.on('PeerLeft', function (id) { onPeerLeft(id); });
            connection.on('Admitted', function (peers) { onAdmitted(peers); });
            connection.on('WaitingUpdated', function (list) { onWaitingUpdated(list); });
            connection.on('DoctorJoined', function (p) { onDoctorJoined(p); });
            connection.on('DoctorLeft', function () { onDoctorLeft(); });
            connection.on('Offer', function (fromId, sdp) { handleOffer(fromId, sdp); });
            connection.on('Answer', function (fromId, sdp) { handleAnswer(fromId, sdp); });
            connection.on('IceCandidate', function (fromId, candidateJson) { handleIce(fromId, candidateJson); });

            connection.onreconnecting(function () {
                setStatus('Reconnecting…', 'warn');
            });
            connection.onreconnected(async function () {
                Object.keys(peers).forEach(closePeer);
                pendingIce = {};
                try {
                    myId = connection.connectionId;
                    var snapshot = await connection.invoke('JoinRoom', appointmentId);
                    await handleJoinSnapshot(snapshot);
                } catch (err) {
                    setStatus('Reconnect failed', 'err');
                    setWarning('The call could not reconnect. Refresh the page to rejoin.');
                }
            });
            connection.onclose(function () {
                if (!leaving) setStatus('Disconnected', 'err');
            });

            try {
                await connection.start();
                myId = connection.connectionId;
                var snapshot = await connection.invoke('JoinRoom', appointmentId);
                await handleJoinSnapshot(snapshot);
            } catch (err) {
                setStatus('Not connected', 'err');
                var reason = err && err.message ? String(err.message) : 'Could not join the video consultation.';
                setWarning(reason + ' Check that you are signed in and that this consultation is still active, then refresh.');
            }
        }

        connect();
    });
})();
