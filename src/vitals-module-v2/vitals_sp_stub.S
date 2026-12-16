.text
.p2align 4
.global vitals_sp_stub_begin,vitals_sp_stub_end,vitals_sp_stub_state,vitals_sp_stub_resume,vitals_sp_stub_branch
// N5 negative-delta path. RemoteState is 296 bytes; settings=0x20 is SP lock.
// Preserve every scratch register and original flags before choosing ADD/ADD0.
// No XMM/MXCSR operations or external calls occur in this stub.
vitals_sp_stub_begin:
    pushfq
    push %rax
    push %rdx
    push %r8
    push %r9
    push %r10
    push %r11
    push %r12
    push %r13
    sub $8,%rsp
    mov vitals_sp_stub_state(%rip),%r10
    # SP is neutral unless the explicit lock option is published.  Check this
    # before the heartbeat counter and clock/root validation so a connected
    # idle game only pays the small save/restore cost of the trampoline.
    cmpl $0,204(%r10)
    je vitals_sp_native
    lock incq 88(%r10)
    cmpl $0x20,204(%r10)
    jne vitals_sp_native
    test %ebx,%ebx
    jns vitals_sp_native
    mov 240(%r10),%r9d
    test %r9d,%r9d
    jz vitals_sp_native
    test $1,%r9d
    jnz vitals_sp_native
    mov 248(%r10),%r8d
    shl $32,%r8
    mov 244(%r10),%edx
    or %rdx,%r8
    cmp 240(%r10),%r9d
    jne vitals_sp_native
    mov $0x7ffe0008,%r11d
    movl $3,(%rsp)
vitals_sp_clock_retry:
    mov 4(%r11),%edx
    mov (%r11),%r9d
    cmp 8(%r11),%edx
    jne vitals_sp_clock_unstable
    shl $32,%rdx
    or %r9,%rdx
    sub %r8,%rdx
    cmp $5000000,%rdx
    ja vitals_sp_native
    jmp vitals_sp_clock_valid
vitals_sp_clock_unstable:
    decl (%rsp)
    jnz vitals_sp_clock_retry
    jmp vitals_sp_native
vitals_sp_clock_valid:
    cmp %rcx,%rsi
    jne vitals_sp_native
    mov 208(%r10),%r8
    test %r8,%r8
    jz vitals_sp_native
    mov (%r8),%r8
    test %r8,%r8
    jz vitals_sp_native
    cmp %rcx,%r8
    jne vitals_sp_native
    cmp 256(%r10),%rcx
    jne vitals_sp_native
    mov 0x1e00(%rcx),%r13
    test %r13,%r13
    jz vitals_sp_native
    // Saved original RDX, at hook, is 56 bytes above this scratch frame.
    cmp 56(%rsp),%r13
    jne vitals_sp_native
    mov 216(%r10),%r8
    test %r8,%r8
    jz vitals_sp_native
    cmp (%r8),%r13
    jne vitals_sp_native
    cmp 264(%r10),%r13
    jne vitals_sp_native
    cmpl $0,0x2c717c(%r13)
    jne vitals_sp_native
    mov 0x2e61f8(%r13),%r12
    test %r12,%r12
    jz vitals_sp_native
    cmp 272(%r10),%r12
    jne vitals_sp_native
    cmpl $1,0x78(%r12)
    jne vitals_sp_native
    mov 0x3550(%r12),%edx
    dec %edx
    cmp $19,%edx
    ja vitals_sp_native
    imul $0x78,%rdx,%rdx
    cmp 0x2ebc28(%r13,%rdx),%r12
    jne vitals_sp_native
    lea 0x2ebc28(%r13),%r11
    mov $20,%r9d
    xor %r8d,%r8d
vitals_sp_slot_loop:
    cmp (%r11),%r12
    jne vitals_sp_slot_next
    inc %r8d
    cmp $1,%r8d
    ja vitals_sp_native
vitals_sp_slot_next:
    add $0x78,%r11
    dec %r9d
    jnz vitals_sp_slot_loop
    cmp $1,%r8d
    jne vitals_sp_native
    mov (%r12),%rdx
    cmp 40(%r10),%rdx
    jb vitals_sp_native
    mov 40(%r10),%r11
    add 232(%r10),%r11
    jc vitals_sp_native
    sub $0x3d0,%r11
    jc vitals_sp_native
    cmp %r11,%rdx
    ja vitals_sp_native
    mov 224(%r10),%r11
    cmp 0x3c8(%rdx),%r11
    jne vitals_sp_native
    mov 0x1088(%r12),%edx
    cmp $0x3f800000,%edx
    jb vitals_sp_native
    cmp $0x461c3c00,%edx
    ja vitals_sp_native
    mov 0x20e58(%rcx),%edx
    test %edx,%edx
    js vitals_sp_native
    mov 0x2c711c(%r13),%eax
    cmp $100,%eax
    jge vitals_sp_max_lowered
    mov $100,%eax
vitals_sp_max_lowered:
    cmp $200,%eax
    jle vitals_sp_max_clamped
    mov $200,%eax
vitals_sp_max_clamped:
    imul $100,%eax,%eax
    cmp %eax,%edx
    ja vitals_sp_native
    cmpl $0x20,204(%r10)
    jne vitals_sp_native
vitals_sp_locked:
    add $8,%rsp
    pop %r13
    pop %r12
    pop %r11
    pop %r10
    pop %r9
    pop %r8
    pop %rdx
    pop %rax
    popfq
    addl $0,0x20e58(%rcx)
    jmp vitals_sp_relocate
vitals_sp_native:
    add $8,%rsp
    pop %r13
    pop %r12
    pop %r11
    pop %r10
    pop %r9
    pop %r8
    pop %rdx
    pop %rax
    popfq
    addl %ebx,0x20e58(%rcx)
vitals_sp_relocate:
    .byte 0x78,0x0e
    .byte 0xff,0x25,0,0,0,0
vitals_sp_stub_branch: .quad 0
    .byte 0x33,0xed // Preserve the frozen native XOR encoding, not GNU-as 31 ed.
    .byte 0xff,0x25,0,0,0,0
vitals_sp_stub_resume: .quad 0
.p2align 3
vitals_sp_stub_state: .quad 0
vitals_sp_stub_end:
