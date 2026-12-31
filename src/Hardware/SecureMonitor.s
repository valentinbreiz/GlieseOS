// The call an ARM64 kernel makes to the firmware that runs above it, by the SMC Calling
// Convention: the function in x0, its arguments after it, the answer in x0. The firmware may
// change x0 to x17, which a C function may too.

.global gliese_secure_monitor_call

.text
.balign 4

// int gliese_secure_monitor_call(uint function): a function that takes no argument.
gliese_secure_monitor_call:
    mov     w0, w0
    mov     x1, xzr
    mov     x2, xzr
    mov     x3, xzr
    smc     #0
    ret
