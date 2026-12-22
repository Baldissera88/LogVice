namespace LogVice
{
    using System.Collections.Generic;

    // The NTSTATUS values that servicing and setup logs often show. An NTSTATUS is written as it is (0xC000000D), or
    // wrapped in an HRESULT with the bit 0x10000000 set (HRESULT_FROM_NT, 0xD000000D). Only values that are certain are
    // here; any other code is not explained.
    public static class NtStatus
    {
        static readonly Dictionary<uint, string> Table = new Dictionary<uint, string>
        {
            { 0xC0000001, "STATUS_UNSUCCESSFUL: The operation was unsuccessful" },
            { 0xC0000002, "STATUS_NOT_IMPLEMENTED: The operation is not implemented" },
            { 0xC0000005, "STATUS_ACCESS_VIOLATION: Access violation" },
            { 0xC0000008, "STATUS_INVALID_HANDLE: The handle is invalid" },
            { 0xC000000D, "STATUS_INVALID_PARAMETER: Invalid parameter" },
            { 0xC000000F, "STATUS_NO_SUCH_FILE: The file was not found" },
            { 0xC0000010, "STATUS_INVALID_DEVICE_REQUEST: The request is not valid for the device" },
            { 0xC0000011, "STATUS_END_OF_FILE: The end of the file was reached" },
            { 0xC0000017, "STATUS_NO_MEMORY: Not enough memory" },
            { 0xC0000022, "STATUS_ACCESS_DENIED: Access was denied" },
            { 0xC0000023, "STATUS_BUFFER_TOO_SMALL: The buffer is too small" },
            { 0xC0000033, "STATUS_OBJECT_NAME_INVALID: The object name is not valid" },
            { 0xC0000034, "STATUS_OBJECT_NAME_NOT_FOUND: The object name was not found" },
            { 0xC0000035, "STATUS_OBJECT_NAME_COLLISION: The object name already exists" },
            { 0xC000003A, "STATUS_OBJECT_PATH_NOT_FOUND: The object path was not found" },
            { 0xC0000043, "STATUS_SHARING_VIOLATION: The file is in use by another process" },
            { 0xC0000056, "STATUS_DELETE_PENDING: The object is waiting to be deleted" },
            { 0xC000007F, "STATUS_DISK_FULL: The disk is full" },
            { 0xC000009A, "STATUS_INSUFFICIENT_RESOURCES: Not enough system resources" },
            { 0xC00000BA, "STATUS_FILE_IS_A_DIRECTORY: The file is a folder" },
            { 0xC00000BB, "STATUS_NOT_SUPPORTED: The request is not supported" },
            { 0xC0000101, "STATUS_DIRECTORY_NOT_EMPTY: The folder is not empty" },
            { 0xC0000103, "STATUS_NOT_A_DIRECTORY: The path is not a folder" },
            { 0xC0000121, "STATUS_CANNOT_DELETE: The file cannot be deleted" },
            { 0xC0000135, "STATUS_DLL_NOT_FOUND: A DLL was not found" },
            { 0xC0000139, "STATUS_ENTRYPOINT_NOT_FOUND: A function was not found in a DLL" },
            { 0xC0000142, "STATUS_DLL_INIT_FAILED: A DLL could not start" },
            { 0xC000017C, "STATUS_KEY_DELETED: The registry key is marked for deletion" },
            { 0xC0000225, "STATUS_NOT_FOUND: The object was not found" },
            { 0xC0000409, "STATUS_STACK_BUFFER_OVERRUN: A program stopped on a fatal error" }
        };

        public static bool IsNt(uint u)
        {
            uint top = u & 0xF0000000;
            return top == 0xC0000000 || top == 0xD0000000;
        }

        // The text of an NTSTATUS, plain or wrapped in an HRESULT. Null when it is not in the table.
        public static string Text(uint u)
        {
            string s;
            if (!IsNt(u)) return null;
            return Table.TryGetValue(u & ~0x10000000u, out s) ? s : null;
        }
    }
}
