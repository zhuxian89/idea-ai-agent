import AppKit

@MainActor
final class RelayTabBar: NSStackView {
    var selectNode: ((RelayNode) -> Void)?
    var closeNode: ((RelayNode) -> Void)?
    var addNode: (() -> Void)?
    private let add = NSButton()
    private let more = NSButton()
    private var hiddenTabs: [RelayTab] = []
    private var signature: [String] = []

    init() {
        super.init(frame: .zero)
        orientation = .horizontal
        alignment = .centerY
        spacing = 4
        edgeInsets = NSEdgeInsets(top: 2, left: 2, bottom: 2, right: 10)
        add.image = NSImage(systemSymbolName: "plus", accessibilityDescription: "添加节点")
        add.toolTip = "添加节点"
        add.setAccessibilityLabel("添加节点")
        add.symbolConfiguration = NSImage.SymbolConfiguration(pointSize: 13, weight: .medium)
        add.widthAnchor.constraint(equalToConstant: 26).isActive = true
        add.target = self
        add.action = #selector(addClicked)
        addArrangedSubview(add)
        more.title = "更多"
        more.font = .systemFont(ofSize: 12)
        more.toolTip = "更多节点"
        for button in [add, more] {
            button.bezelStyle = .accessoryBarAction
            button.showsBorderOnlyWhileMouseInside = true
            button.heightAnchor.constraint(equalToConstant: 24).isActive = true
        }
        more.target = self
        more.action = #selector(moreClicked)
    }

    required init?(coder: NSCoder) { fatalError("init(coder:) is unavailable") }

    func display(_ tabs: [RelayTab], selected: MacModePage, available: CGFloat) {
        let labels = tabs.map { tab -> String in
            let others = tabs.filter { $0.node != tab.node && $0.name == tab.name }
            if others.contains(where: { $0.account.id == tab.account.id }) {
                return "\(tab.name) · \(tab.node.id.suffix(6))"
            }
            return others.isEmpty ? tab.name : "\(tab.name) · \(tab.account.email)"
        }
        let closeWidth: CGFloat = 18
        let widthsForText = labels.map { min(160, ceil(($0 as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: 12, weight: .medium)]).width) + 6) }
        let tabInset: CGFloat = 5
        var widths = widthsForText.map { $0 + closeWidth + 2 * tabInset + spacing }
        var remaining = available - edgeInsets.left - edgeInsets.right - add.fittingSize.width - spacing
        let overflowing = widths.reduce(0, +) > remaining
        if overflowing { remaining -= more.fittingSize.width + spacing }
        var visible = Set<Int>()
        let selectedIndex = tabs.firstIndex { $0.page === selected }
        if let index = selectedIndex { widths[index] = min(widths[index], max(49, floor(remaining))) }
        if let index = selectedIndex { visible.insert(index); remaining -= widths[index] }
        for index in tabs.indices where !visible.contains(index) && widths[index] <= remaining {
            visible.insert(index)
            remaining -= widths[index]
        }
        hiddenTabs = tabs.indices.filter { !visible.contains($0) }.map { tabs[$0] }
        let next = tabs.indices.map { "\(ObjectIdentifier(tabs[$0].page))|\(labels[$0])|\(visible.contains($0))|\(widths[$0])|\($0 == selectedIndex)" }
        if next == signature, add.superview != nil { return }
        signature = next
        for view in arrangedSubviews { removeArrangedSubview(view); view.removeFromSuperview() }
        for index in tabs.indices where visible.contains(index) {
            let tab = tabs[index]
            let button = RelayNodeButton(title: labels[index], node: tab.node, target: self, action: #selector(tabClicked(_:)))
            let selected = index == selectedIndex
            button.font = .systemFont(ofSize: 12, weight: selected ? .medium : .regular)
            button.contentTintColor = selected ? .labelColor : .secondaryLabelColor
            button.setAccessibilityValue(selected ? 1 : 0)
            button.isBordered = false
            button.lineBreakMode = .byTruncatingMiddle
            button.toolTip = "\(tab.account.email) · \(tab.name) · \(tab.node.id)"
            button.widthAnchor.constraint(equalToConstant: widths[index] - closeWidth - 2 * tabInset - spacing).isActive = true
            let close = RelayNodeButton(title: "", node: tab.node, target: self, action: #selector(closeClicked(_:)))
            close.image = NSImage(systemSymbolName: "xmark", accessibilityDescription: nil)
            close.symbolConfiguration = NSImage.SymbolConfiguration(pointSize: 9, weight: .medium)
            close.bezelStyle = .accessoryBarAction
            close.showsBorderOnlyWhileMouseInside = true
            close.contentTintColor = .secondaryLabelColor
            let closeLabel = "关闭\(labels[index])"
            close.toolTip = closeLabel
            close.setAccessibilityLabel(closeLabel)
            close.widthAnchor.constraint(equalToConstant: closeWidth).isActive = true
            let chip = RelayTabChip(views: [button, close])
            chip.isSelected = selected
            chip.spacing = 0
            chip.edgeInsets = NSEdgeInsets(top: 0, left: tabInset, bottom: 0, right: tabInset)
            chip.heightAnchor.constraint(equalToConstant: 24).isActive = true
            addArrangedSubview(chip)
        }
        if !hiddenTabs.isEmpty { addArrangedSubview(more) }
        addArrangedSubview(add)
    }

    @objc private func addClicked() { addNode?() }
    @objc private func tabClicked(_ button: RelayNodeButton) { selectNode?(button.node) }
    @objc private func closeClicked(_ button: RelayNodeButton) { closeNode?(button.node) }
    @objc private func moreClicked() {
        overflowMenu().popUp(positioning: nil, at: NSPoint(x: 0, y: -3), in: more)
    }

    func overflowMenu() -> NSMenu {
        let menu = NSMenu()
        for tab in hiddenTabs {
            let item = menu.addItem(withTitle: "\(tab.name) · \(tab.account.email) · \(tab.node.id.suffix(6))", action: #selector(menuClick(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = tab.node
        }
        return menu
    }
    @objc private func menuClick(_ item: NSMenuItem) {
        if let node = item.representedObject as? RelayNode { selectNode?(node) }
    }
}

private final class RelayTabChip: NSStackView {
    var isSelected = false

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        guard isSelected else { return }
        NSColor.quaternaryLabelColor.setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 6, yRadius: 6).fill()
    }
}

private final class RelayNodeButton: NSButton {
    let node: RelayNode
    init(title: String, node: RelayNode, target: AnyObject, action: Selector) {
        self.node = node
        super.init(frame: .zero)
        self.title = title
        self.target = target
        self.action = action
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) is unavailable") }
}
