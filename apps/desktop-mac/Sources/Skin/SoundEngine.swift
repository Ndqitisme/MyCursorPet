import AppKit
import AVFoundation
import Foundation

/// Lightweight macOS audio player backed by AVAudioPlayer with NSSound fallback.
/// Reads skin-pack `.wav`/`.m4a`/`.mp3` files without requiring any external audio library.
public final class SoundEngine {
    public var isMuted: Bool = false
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
    private var overlappingPlayers: [AVAudioPlayer] = []
    private var lastPlayedAt: [String: TimeInterval] = [:]
    private let minCueIntervalSec: TimeInterval = 0.04

    public init() {}

    public func configure(for skin: LoadedSkin) {
        stopAll()
        cachedPlayers.removeAll()
        overlappingPlayers.removeAll()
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
                overlappingPlayers.append(overlap)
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
            nsSound.volume = gain
            nsSound.play()
        }
    }

    public func stopAll() {
        for player in cachedPlayers.values where player.isPlaying {
            player.stop()
        }
        for player in overlappingPlayers where player.isPlaying {
            player.stop()
        }
        overlappingPlayers.removeAll()
    }

    private func applyVolumeToCachedPlayers() {
        let gain = effectiveVolume
        for player in cachedPlayers.values {
            player.volume = gain
        }
        for player in overlappingPlayers {
            player.volume = gain
        }
    }

    private func pruneFinishedOverlappingPlayers() {
        overlappingPlayers.removeAll { !$0.isPlaying }
        if overlappingPlayers.count > 12 {
            overlappingPlayers.removeFirst(overlappingPlayers.count - 12)
        }
    }
}
