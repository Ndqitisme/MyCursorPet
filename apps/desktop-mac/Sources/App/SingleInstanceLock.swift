import Darwin
import Foundation
import MyCursorPetSkin

/// Kernel-backed POSIX `flock` single-instance guard stored under
/// `~/Library/Application Support/MyCursorPet/app.lock` (auto-released by kernel even on `SIGKILL`).
public final class SingleInstanceLock {
    private var fileDescriptor: Int32 = -1
    public let lockURL: URL

    public init(lockURL: URL? = nil) {
        self.lockURL = lockURL ?? SkinLoader.userAppSupportDirectory.appendingPathComponent("app.lock")
    }

    /// Attempts to acquire an exclusive non-blocking process lock.
    /// Returns `true` if this process is the sole running GUI instance; `false` if another instance holds the lock.
    public func acquire() -> Bool {
        if fileDescriptor >= 0 {
            return true
        }

        let dir = lockURL.deletingLastPathComponent()
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)

        let mode = mode_t(S_IRUSR | S_IWUSR)
        let fd = lockURL.path.withCString { ptr in
            open(ptr, O_CREAT | O_RDWR, mode)
        }
        guard fd >= 0 else {
            return true // Do not block launch on unexpected filesystem read-only failure
        }

        if flock(fd, LOCK_EX | LOCK_NB) != 0 {
            close(fd)
            return false
        }

        // Record active PID for diagnostics (lock ownership is enforced by kernel flock, not PID text)
        _ = ftruncate(fd, 0)
        let pidString = "\(getpid())\n"
        pidString.withCString { cStr in
            _ = write(fd, cStr, strlen(cStr))
        }

        fileDescriptor = fd
        return true
    }

    public func release() {
        if fileDescriptor >= 0 {
            _ = flock(fileDescriptor, LOCK_UN)
            close(fileDescriptor)
            fileDescriptor = -1
        }
    }

    deinit {
        release()
    }
}
