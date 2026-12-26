// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "MyCursorPet",
    platforms: [
        .macOS(.v13)
    ],
    products: [
        .executable(name: "MyCursorPet", targets: ["MyCursorPet"])
    ],
    targets: [
        .target(
            name: "MyCursorPetCore",
            path: "Sources/Core"
        ),
        .target(
            name: "MyCursorPetSkin",
            dependencies: ["MyCursorPetCore"],
            path: "Sources/Skin",
            linkerSettings: [
                .linkedFramework("AppKit"),
                .linkedFramework("CoreGraphics"),
                .linkedFramework("ImageIO"),
                .linkedFramework("AVFoundation"),
            ]
        ),
        .target(
            name: "MyCursorPetOverlay",
            dependencies: ["MyCursorPetCore", "MyCursorPetSkin"],
            path: "Sources/Overlay",
            linkerSettings: [
                .linkedFramework("AppKit"),
                .linkedFramework("CoreGraphics"),
                .linkedFramework("QuartzCore"),
            ]
        ),
        .executableTarget(
            name: "MyCursorPet",
            dependencies: ["MyCursorPetCore", "MyCursorPetSkin", "MyCursorPetOverlay"],
            path: "Sources/App",
            linkerSettings: [
                .linkedFramework("AppKit"),
                .linkedFramework("CoreGraphics"),
                .linkedFramework("QuartzCore"),
                .linkedFramework("AVFoundation"),
                .linkedFramework("Carbon"),
                .linkedFramework("AudioToolbox"),
                .linkedFramework("CoreAudio"),
                .linkedFramework("ServiceManagement"),
            ]
        ),
    ]
)
