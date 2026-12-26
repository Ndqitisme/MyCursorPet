import AppKit
import AVFoundation
import Foundation

/// Lightweight macOS audio player backed by AVAudioPlayer with NSSound fallback.
/// Reads skin-pack `.wav`/`.m4a`/`.mp3` files without requiring any external audio library,
/// and supports clean per-cue stopping when long ambient/sleep/purr states exit.
public final class SoundEngine {
    public var isMuted: Bool = false {
        didSet {
            if isMuted {
                stopAll()
            } else {
                applyVolumeToCachedPlayers()
            }
        }
    }

    public var volume: Float = 0.8 {
        didSet {
            let clamped = max(0.0, min(1.0, volume))
            if clamped != volume {
                volume = clamped
            }
            applyVolumeToCachedPlayers()
        }
    }

    private var skinVolumeScale: Float = 1.0
    private var soundURLs: [String: URL] = [:]
    private var cachedPlayers: [String: AVAudioPlayer] = [:]
    private var overlappingPlayers: [(cue: String, player: AVAudioPlayer)] = []
    private var fallbackSounds: [String: NSSound] = [:]
    private var lastPlayedAt: [String: TimeInterval] = [:]
    private let minCueIntervalSec: TimeInterval = 0.04

    public init() {}

    public func configure(for skin: LoadedSkin) {
        stopAll()
        cachedPlayers.removeAll()
        overlappingPlayers.removeAll()
        fallbackSounds.removeAll()
        lastPlayedAt.removeAll()
        soundURLs = skin.soundURLs
        skinVolumeScale = skin.manifest.resolvedVolumeScale
    }

    public var effectiveVolume: Float {
        isMuted ? 0.0 : max(0.0, min(1.0, volume * skinVolumeScale))
    }

    public func play(cue: String?) {
        guard let cue, !cue.isEmpty else { return }
        let gain = effectiveVolume
        guard gain > 0.001 else { return }
        guard let url = soundURLs[cue] else { return }

        let now = ProcessInfo.processInfo.systemUptime
        if let previous = lastPlayedAt[cue], now - previous < minCueIntervalSec {
            return
        }
        lastPlayedAt[cue] = now

        pruneFinishedOverlappingPlayers()

        if let cached = cachedPlayers[cue] {
            if !cached.isPlaying {
                cached.volume = gain
                cached.currentTime = 0
                cached.play()
                return
            }
            // Spawn a short-lived player so rapid overlapping clicks sound crisp
            if let overlap = try? AVAudioPlayer(contentsOf: url) {
                overlap.volume = gain
                overlap.prepareToPlay()
                overlap.play()
                overlappingPlayers.append((cue: cue, player: overlap))
                return
            }
        }

        if let player = try? AVAudioPlayer(contentsOf: url) {
            player.volume = gain
            player.prepareToPlay()
            player.play()
            cachedPlayers[cue] = player
            return
        }

        // Graceful fallback via AppKit NSSound
        if let nsSound = NSSound(contentsOf: url, byReference: true) {
            if let previous = fallbackSounds[cue], previous.isPlaying {
                previous.stop()
            }
            nsSound.volume = gain
            nsSound.play()
            fallbackSounds[cue] = nsSound
        }
    }

    /// Cleanly stops any active playback for a specific cue (e.g., long `sleep`, `purr_turn`, `roll`, `loading`, or act voices on state exit).
    public func stop(cue: String) {
        guard !cue.isEmpty else { return }
        if let player = cachedPlayers[cue], player.isPlaying {
            player.stop()
            player.currentTime = 0
        }
        for entry in overlappingPlayers where entry.cue == cue {
            if entry.player.isPlaying {
                entry.player.stop()
            }
        }
        overlappingPlayers.removeAll { $0.cue == cue }
        if let fallback = fallbackSounds.removeValue(forKey: cue), fallback.isPlaying {
            fallback.stop()
        }
        lastPlayedAt.removeValue(forKey: cue)
    }

    public func stopAll() {
        for player in cachedPlayers.values where player.isPlaying {
            player.stop()
            player.currentTime = 0
        }
        for entry in overlappingPlayers where entry.player.isPlaying {
            entry.player.stop()
        }
        overlappingPlayers.removeAll()
        for sound in fallbackSounds.values where sound.isPlaying {
            sound.stop()
        }
        fallbackSounds.removeAll()
    }

    private func applyVolumeToCachedPlayers() {
        let gain = effectiveVolume
        for player in cachedPlayers.values {
            player.volume = gain
        }
        for entry in overlappingPlayers {
            entry.player.volume = gain
        }
        for sound in fallbackSounds.values {
            sound.volume = gain
        }
    }

    private func pruneFinishedOverlappingPlayers() {
        overlappingPlayers.removeAll { !$0.player.isPlaying }
        if overlappingPlayers.count > 12 {
            overlappingPlayers.removeFirst(overlappingPlayers.count - 12)
        }
    }
}
