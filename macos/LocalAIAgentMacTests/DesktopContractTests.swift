import XCTest

final class DesktopContractTests: XCTestCase {
    @MainActor
    func testSharedNavigation() throws {
        let file = try XCTUnwrap(Bundle(for: Self.self).url(forResource: "contract", withExtension: "json"))
        let rows = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any])
        let picker = MacModePage(mode: .relay, dataStore: .nonPersistent())
        for row in try XCTUnwrap(rows["navigation"] as? [[Any]]) {
            picker.node = (row[0] as? String).map { RelayNode(accountID: "test", id: $0) }
            let url = try XCTUnwrap(URL(string: try XCTUnwrap(row[1] as? String)))
            let actual = picker.interceptRelayURL(url) ? "routeNode" : String(describing: picker.policy(url))
            XCTAssertEqual(actual, row[2] as? String, url.absoluteString)
        }
    }

    func testSharedContract() throws {
        let file = try XCTUnwrap(Bundle(for: Self.self).url(forResource: "contract", withExtension: "json"))
        let data = try Data(contentsOf: file)
        let rows = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        for row in try XCTUnwrap(rows["loopback"] as? [[Any]]) {
            let raw = try XCTUnwrap(row[0] as? String)
            XCTAssertEqual(LoopbackOrigin(raw) != nil, row[1] as? Bool, raw)
        }
        func descriptor(_ port: Int, _ token: String) throws -> LocalHostDescriptor {
            let body: [String: Any] = ["protocol": 1, "mode": "standalone", "url": "http://127.0.0.1:\(port)", "token": token]
            return try JSONDecoder().decode(LocalHostDescriptor.self, from: JSONSerialization.data(withJSONObject: body))
        }
        for row in try XCTUnwrap(rows["tokens"] as? [[String]]) {
            XCTAssertEqual(try descriptor(7001, row[0]).signInURL.query, "ide_token=" + row[1])
        }
        for row in try XCTUnwrap(rows["links"] as? [[Any]]) {
            let raw = try XCTUnwrap(row[0] as? String)
            XCTAssertEqual(DeepLink.parse(try XCTUnwrap(URL(string: raw)))?.absoluteString, row[1] as? String, raw)
        }
        for row in try XCTUnwrap(rows["external"] as? [[Any]]) {
            XCTAssertEqual(NavigationPolicy.bridgeExternalURL(try XCTUnwrap(row[0] as? String)) != nil, row[1] as? Bool)
        }
        let restore = try XCTUnwrap(rows["restore"] as? [String])
        let initial = try XCTUnwrap(URL(string: restore[0]))
        let changed = try descriptor(7002, "new")
        var connection = LocalConnection(descriptor: try descriptor(7001, "old"), target: initial)
        for expected in try XCTUnwrap(rows["renew"] as? [Bool]) {
            let next = try connection.recover(failedURL: initial) { changed }
            XCTAssertEqual(next != nil, expected)
            if let next { XCTAssertEqual(next.step.target?.absoluteString, restore[1]); connection = next }
        }
    }
}
