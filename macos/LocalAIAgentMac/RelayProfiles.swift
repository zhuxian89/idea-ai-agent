import CryptoKit
import Foundation
import Security
import WebKit

struct RelayAccount: Codable, Equatable {
    let id: String
    let email: String
}

struct RelayNode: Hashable {
    let accountID: String
    let id: String

    static func id(in url: URL) -> String? {
        guard NavigationPolicy.sameOrigin(url) else { return nil }
        let parts = url.pathComponents
        return parts.count >= 3 && parts[1] == "n" ? parts[2] : nil
    }
}

struct RelayTab {
    let node: RelayNode
    let account: RelayAccount
    let name: String
    let page: MacModePage
}

/// Only the Relay login cookie travels from the account picker into a node's own WebKit store.
@MainActor
final class RelayProfiles {
    static let shared = RelayProfiles(persistent: true)
    private let persistent: Bool
    private var stores: [String: [UUID: WKWebsiteDataStore]] = [:]
    private var latest: [String: HTTPCookie] = [:]
    private(set) var accounts: [RelayAccount]
    private let accountsKey = "relay.savedAccounts.v1"

    init(persistent: Bool) {
        self.persistent = persistent
        if persistent, let data = UserDefaults.standard.data(forKey: accountsKey) {
            accounts = (try? JSONDecoder().decode([RelayAccount].self, from: data)) ?? []
        } else { accounts = [] }
    }

    func store(accountID: String, nodeID: String? = nil) -> WKWebsiteDataStore {
        let components = [AppleShell.relayBaseURL.absoluteString, accountID] + (nodeID.map { [$0] } ?? [])
        let bytes = Array(SHA256.hash(data: try! JSONEncoder().encode(components)))
        let id = UUID(uuid: (bytes[0], bytes[1], bytes[2], bytes[3], bytes[4], bytes[5], bytes[6], bytes[7],
                             bytes[8], bytes[9], bytes[10], bytes[11], bytes[12], bytes[13], bytes[14], bytes[15]))
        if let store = stores[accountID]?[id] { return store }
        let store: WKWebsiteDataStore
        if #available(macOS 14.0, *), persistent {
            store = WKWebsiteDataStore(forIdentifier: id)
        } else {
            store = .nonPersistent()
        }
        stores[accountID, default: [:]][id] = store
        return store
    }

    func authenticatedStore(for node: RelayNode) async throws -> WKWebsiteDataStore {
        let result = store(accountID: node.accountID, nodeID: node.id)
        guard let session = latest[node.accountID] else { throw URLError(.userAuthenticationRequired) }
        await result.httpCookieStore.setCookie(session)
        return result
    }

    static func session(in store: WKWebsiteDataStore) async -> HTTPCookie? {
        await store.httpCookieStore.allCookies().first {
            $0.name == "mindfs_cloud_session" && $0.isHTTPOnly && $0.domain.lowercased() == AppleShell.relayBaseURL.host?.lowercased()
                && $0.path == "/" && ($0.expiresDate ?? .distantPast) > Date()
        }
    }

    func remember(_ account: RelayAccount, cookie: HTTPCookie) async throws {
        let previous = latest[account.id]
        if previous?.value != cookie.value || (previous?.expiresDate ?? .distantPast) < (cookie.expiresDate ?? .distantPast) {
            try await save(cookie, for: account.id)
        }
        accounts.removeAll { $0.id == account.id }
        accounts.append(account)
        if persistent { UserDefaults.standard.set(try JSONEncoder().encode(accounts), forKey: accountsKey) }
    }

    func session(for account: RelayAccount) async throws -> HTTPCookie? {
        if let cookie = await Self.session(in: store(accountID: account.id)) { return cookie }
        if #available(macOS 14.0, *) { return nil }
        guard persistent else { return nil }
        var query = keychainQuery(account.id)
        query[kSecReturnData] = true
        var result: CFTypeRef?
        let status = SecItemCopyMatching(query as CFDictionary, &result)
        if status == errSecItemNotFound { return nil }
        guard status == errSecSuccess, let data = result as? Data else { throw keychainError(status) }
        let properties = try PropertyListSerialization.propertyList(from: data, format: nil) as? [HTTPCookiePropertyKey: Any]
        guard let properties, let cookie = HTTPCookie(properties: properties), let expiry = cookie.expiresDate, expiry > Date() else { return nil }
        return cookie
    }

    func renew(_ cookie: HTTPCookie, for account: RelayAccount) async throws {
        guard let previous = latest[account.id], previous.value == cookie.value,
              (cookie.expiresDate ?? .distantPast) > (previous.expiresDate ?? .distantPast) else { return }
        try await save(cookie, for: account.id)
    }

    private func save(_ cookie: HTTPCookie, for id: String) async throws {
        // WebKit may return Max-Age. Copy the absolute expiry so mirroring a cookie cannot extend it.
        var properties = cookie.properties ?? [:]
        properties.removeValue(forKey: .maximumAge)
        properties[.expires] = cookie.expiresDate
        guard let fixed = HTTPCookie(properties: properties), fixed.isHTTPOnly else { throw URLError(.cannotParseResponse) }
        if #unavailable(macOS 14.0), persistent {
            var saved: [String: Any] = ["Name": fixed.name, "Value": fixed.value, "Domain": fixed.domain,
                                        "Path": fixed.path, "HttpOnly": "TRUE", "SameSite": "Lax"]
            saved["Expires"] = fixed.expiresDate
            if fixed.isSecure { saved["Secure"] = "TRUE" }
            let data = try PropertyListSerialization.data(fromPropertyList: saved, format: .binary, options: 0)
            var query = keychainQuery(id)
            let status = SecItemUpdate(query as CFDictionary, [kSecValueData: data] as CFDictionary)
            if status == errSecItemNotFound {
                query[kSecValueData] = data
                query[kSecAttrAccessible] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
                let add = SecItemAdd(query as CFDictionary, nil)
                guard add == errSecSuccess else { throw keychainError(add) }
            } else if status != errSecSuccess { throw keychainError(status) }
        }
        latest[id] = fixed
        let accountStore = store(accountID: id)
        await accountStore.httpCookieStore.setCookie(fixed)
        for nodeStore in stores[id, default: [:]].values where nodeStore !== accountStore {
            let existing = await Self.session(in: nodeStore)
            guard latest[id] === fixed else { return }
            if existing?.value != fixed.value || (existing?.expiresDate ?? .distantPast) < (fixed.expiresDate ?? .distantPast) {
                await nodeStore.httpCookieStore.setCookie(fixed)
            }
        }
    }

    private func keychainQuery(_ id: String) -> [CFString: Any] {
        [kSecClass: kSecClassGenericPassword, kSecAttrService: "com.localaiagent.mac.relay", kSecAttrAccount: id]
    }

    private func keychainError(_ status: OSStatus) -> NSError {
        NSError(domain: NSOSStatusErrorDomain, code: Int(status))
    }
}
