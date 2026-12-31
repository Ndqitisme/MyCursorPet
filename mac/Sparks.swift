import AppKit
import Metal
import QuartzCore

// Draws the powers with the shader of the Windows app: its HLSL text, reworded as Metal when the app starts.
final class SparkPainter {
    static let shared = SparkPainter()
    let device: MTLDevice
    private let queue: MTLCommandQueue, pipeline: MTLRenderPipelineState
    private struct View { var x, y, width, height: Float }

    // Every Mac that runs macOS 14 has Metal. Without it the pet simply has no sparks.
    private init?() {
        guard let device = MTLCreateSystemDefaultDevice(), let queue = device.makeCommandQueue() else { return nil }
        do {
            let library = try device.makeLibrary(source: Self.metal(Core.ask("shader")), options: nil)
            let d = MTLRenderPipelineDescriptor()
            d.vertexFunction = library.makeFunction(name: "spark_vertex")
            d.fragmentFunction = library.makeFunction(name: "spark_fragment")
            let c = d.colorAttachments[0]!
            c.pixelFormat = .bgra8Unorm
            c.isBlendingEnabled = true // premultiplied, as on Windows
            c.sourceRGBBlendFactor = .one; c.sourceAlphaBlendFactor = .one
            c.destinationRGBBlendFactor = .oneMinusSourceAlpha; c.destinationAlphaBlendFactor = .oneMinusSourceAlpha
            pipeline = try device.makeRenderPipelineState(descriptor: d)
        } catch {
            NSLog("MyCursorPet: the power shader did not compile: \(error)")
            return nil
        }
        self.device = device
        self.queue = queue
    }

    // The two languages differ in a few names, in how entry points are declared and in what `smoothstep` does with swapped edges.
    static func metal(_ hlsl: String) -> String {
        var s = hlsl
        func cut(_ from: String, _ to: String) {
            let a = s.range(of: from)!, b = s.range(of: to, range: a.upperBound..<s.endIndex)!
            s.replaceSubrange(a.lowerBound..<b.lowerBound, with: "")
        }
        cut("struct Spark {", "struct VOut {")
        cut("struct VOut {", "VOut vs(")
        s = s.replacingOccurrences(of: "VOut vs(uint v : SV_VertexID, uint i : SV_InstanceID) {", with: """
            vertex VOut spark_vertex(uint v [[vertex_id]], uint i [[instance_id]], constant float4 &view [[buffer(0)]], const device Spark *sp [[buffer(1)]]) {
            """)
        s = s.replacingOccurrences(of: "float4 ps(VOut inp) : SV_Target {", with: "fragment float4 spark_fragment(VOut inp [[stage_in]]) {")
        for (from, to) in [("lerp(", "mix("), ("frac(", "fract("), ("smoothstep(", "soft(")] { s = s.replacingOccurrences(of: from, with: to) }
        return """
            #include <metal_stdlib>
            using namespace metal;
            struct Spark { packed_float4 ab; packed_float4 color; packed_float4 shape; };
            struct VOut { float4 pos [[position]]; float2 p; float4 color [[flat]]; float4 ab [[flat]]; float4 shape [[flat]]; };
            static float soft(float a, float b, float x) { float t = saturate((x - a) / (b - a)); return t * t * (3.0 - 2.0 * t); }

            """ + s.replacingOccurrences(of: "Spark q = sp[i];", with: "Spark q = sp[i]; float4 qab = q.ab, qshape = q.shape;")
                .replacingOccurrences(of: "float2 a = q.ab.xy, b = q.ab.zw,", with: "float2 a = qab.xy, b = qab.zw,")
                .replacingOccurrences(of: "q.shape.", with: "qshape.")
    }

    private func encode(_ sparks: UnsafePointer<Float>?, _ count: Int, origin: CGPoint, size: CGSize, to texture: MTLTexture, _ commands: MTLCommandBuffer) {
        let pass = MTLRenderPassDescriptor()
        pass.colorAttachments[0].texture = texture
        pass.colorAttachments[0].loadAction = .clear
        pass.colorAttachments[0].clearColor = MTLClearColor(red: 0, green: 0, blue: 0, alpha: 0)
        pass.colorAttachments[0].storeAction = .store
        let encoder = commands.makeRenderCommandEncoder(descriptor: pass)!
        if count > 0, let sparks, let buffer = device.makeBuffer(bytes: sparks, length: count * 48, options: .storageModeShared) {
            var view = View(x: Float(origin.x), y: Float(origin.y), width: Float(size.width), height: Float(size.height))
            encoder.setRenderPipelineState(pipeline)
            encoder.setVertexBytes(&view, length: 16, index: 0)
            encoder.setVertexBuffer(buffer, offset: 0, index: 1)
            encoder.drawPrimitives(type: .triangleStrip, vertexStart: 0, vertexCount: 4, instanceCount: count)
        }
        encoder.endEncoding()
    }

    // Into a layer on screen, in the same transaction that moves the layer.
    func draw(_ l: PetLayer, into layer: CAMetalLayer) {
        layer.drawableSize = CGSize(width: l.width, height: l.height)
        guard let drawable = layer.nextDrawable(), let commands = queue.makeCommandBuffer() else { return }
        encode(l.sparks, Int(l.spark_count), origin: CGPoint(x: l.x, y: l.y), size: layer.drawableSize, to: drawable.texture, commands)
        commands.commit()
        commands.waitUntilScheduled()
        drawable.present()
    }

    func makeLayer() -> CAMetalLayer {
        let layer = CAMetalLayer()
        layer.device = device
        layer.pixelFormat = .bgra8Unorm
        layer.isOpaque = false
        layer.framebufferOnly = true
        layer.presentsWithTransaction = true
        layer.colorspace = Pixels.space
        layer.anchorPoint = .zero
        return layer
    }

    // Into a picture, for tests.
    func image(_ l: PetLayer) -> CGImage? {
        let w = Int(l.width), h = Int(l.height)
        let d = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .bgra8Unorm, width: w, height: h, mipmapped: false)
        d.usage = [.renderTarget, .shaderRead]
        d.storageMode = device.hasUnifiedMemory ? .shared : .managed
        guard let texture = device.makeTexture(descriptor: d), let commands = queue.makeCommandBuffer() else { return nil }
        encode(l.sparks, Int(l.spark_count), origin: CGPoint(x: l.x, y: l.y), size: CGSize(width: w, height: h), to: texture, commands)
        if !device.hasUnifiedMemory, let blit = commands.makeBlitCommandEncoder() { blit.synchronize(resource: texture); blit.endEncoding() }
        commands.commit()
        commands.waitUntilCompleted()
        let g = Pixels.context(w, h)
        texture.getBytes(g.data!, bytesPerRow: g.bytesPerRow, from: MTLRegionMake2D(0, 0, w, h), mipmapLevel: 0)
        return g.makeImage()
    }
}
