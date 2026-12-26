#import <Foundation/Foundation.h>
#import <Security/Security.h>
#include <errno.h>
#include <fcntl.h>
#include <unistd.h>

static NSMutableDictionary *ItemQuery(const char *service, const char *key)
{
    return [NSMutableDictionary dictionaryWithDictionary:@{
        (__bridge id)kSecClass: (__bridge id)kSecClassGenericPassword,
        (__bridge id)kSecAttrService: [NSString stringWithUTF8String:service],
        (__bridge id)kSecAttrAccount: [NSString stringWithUTF8String:key],
        (__bridge id)kSecAttrSynchronizable: @NO
    }];
}

static OSStatus CopyRecord(NSMutableDictionary *query, CFTypeRef *record)
{
    query[(__bridge id)kSecReturnData] = @YES;
    OSStatus status = SecItemCopyMatching((__bridge CFDictionaryRef)query, record);
    [query removeObjectForKey:(__bridge id)kSecReturnData];
    return status;
}

extern "C" OSStatus HypnosKeychainRead(const char *service, const char *key, CFTypeRef *record,
                                      const UInt8 **bytes, int *length)
{
    *record = nullptr;
    *bytes = nullptr;
    *length = 0;
    OSStatus status = CopyRecord(ItemQuery(service, key), record);
    if (status == errSecSuccess)
    {
        // The caller releases the retained record with CFRelease after copying its bytes.
        CFDataRef data = (CFDataRef)*record;
        *bytes = CFDataGetBytePtr(data);
        *length = (int)CFDataGetLength(data);
    }
    return status;
}

extern "C" OSStatus HypnosKeychainWrite(const char *service, const char *key, const UInt8 *bytes, int length)
{
    NSMutableDictionary *query = ItemQuery(service, key);
    NSDictionary *values = @{ (__bridge id)kSecValueData: [NSData dataWithBytes:bytes length:length] };
    OSStatus status = SecItemUpdate((__bridge CFDictionaryRef)query, (__bridge CFDictionaryRef)values);
    if (status != errSecItemNotFound)
        return status;

    [query addEntriesFromDictionary:values];
    query[(__bridge id)kSecAttrAccessible] = (__bridge id)kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly;
    return SecItemAdd((__bridge CFDictionaryRef)query, nullptr);
}

extern "C" OSStatus HypnosKeychainDelete(const char *service, const char *key)
{
    // SecItemDelete alone can succeed before first unlock, even for inaccessible data.
    NSMutableDictionary *query = ItemQuery(service, key);
    CFTypeRef record = nullptr;
    OSStatus status = CopyRecord(query, &record);
    if (record)
        CFRelease(record);
    if (status != errSecSuccess)
        return status;

    return SecItemDelete((__bridge CFDictionaryRef)query);
}

extern "C" int HypnosSyncFile(const char *path)
{
    int descriptor = open(path, O_RDONLY);
    if (descriptor < 0)
        return errno;

    int error = fsync(descriptor) == 0 ? 0 : errno;
    if (close(descriptor) != 0 && error == 0)
        error = errno;
    return error;
}