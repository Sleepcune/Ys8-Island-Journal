.text
.p2align 4
.global vitals_stub_begin,vitals_stub_end,vitals_stub_state,vitals_stub_resume
vitals_stub_begin:
    mov %rcx,%rdi
    movaps %xmm1,%xmm12
    xorps %xmm8,%xmm8
    push %rdx
    push %r10
    push %r11
    push %r8
    push %r9
    sub $24,%rsp
    # Scratch = original hook RSP - 0x40. Original R9 is +0x18;
    # actual endpoint return is hookRSP+0x148 = scratchRSP+0x188.
    movdqu %xmm0,(%rsp)
    stmxcsr 16(%rsp)
    mov vitals_stub_state(%rip),%r10
    # Neutral HP settings are the common connected-but-idle state.  Keep the
    # original instruction path completely untouched and skip all world/root
    # validation until a non-neutral option is published.
    cmpl $0,204(%r10)
    je vitals_done
    # Every supported HP transform only changes bounded negative deltas.
    # Reject healing, zero, NaN and out-of-range values before heartbeat and
    # world traversal, which keeps the high-frequency native path short.
    movd %xmm12,%edx
    test %edx,%edx
    jns vitals_done
    and $0x7fffffff,%edx
    jz vitals_done
    cmp $0x4cbebc20,%edx
    ja vitals_done
    # Validate the option shape before taking the lock fast path.  A lock bit
    # can be combined with an outgoing multiplier, in which case non-player
    # targets still need the complete world validation below.
    mov 204(%r10),%edx
    testl $0xfffff8ec,%edx
    jnz vitals_candidate
    mov %edx,%r9d
    shr $8,%r9d
    cmpl $5,%r9d
    ja vitals_candidate
    testl $16,%edx
    jz vitals_candidate
    cmp 272(%r10),%rdi
    je vitals_lock_fast_guard
    testl $0x700,%edx
    jnz vitals_candidate
    jmp vitals_done
vitals_lock_fast_guard:
    # Keep the player-object guard from the full validation path.  This single
    # stable field read rejects a reused or demoted object without scanning the
    # manager, engine, or player-slot table.
    cmpl $1,0x78(%rdi)
    jne vitals_done
    # The immutable engine root still guards against a stale binding.  Reading
    # the published global and comparing it with the bound value is enough to
    # reject a world replacement while avoiding the expensive character scan.
    mov 216(%r10),%rdx
    mov (%rdx),%rdx
    cmp 264(%r10),%rdx
    jne vitals_done
vitals_candidate:
    lock incq 88(%r10)
    mov 240(%r10),%r9d
    test $1,%r9d
    jnz vitals_done
    mov 248(%r10),%r8d
    shl $32,%r8
    mov 244(%r10),%edx
    or %rdx,%r8
    cmp 240(%r10),%r9d
    jne vitals_done
    mov $0x7ffe0008,%r11d
    movl $3,20(%rsp)
vitals_clock_retry:
    mov 4(%r11),%edx
    mov (%r11),%r9d
    cmp 8(%r11),%edx
    jne vitals_clock_unstable
    shl $32,%rdx
    or %r9,%rdx
    sub %r8,%rdx
    cmp $5000000,%rdx
    ja vitals_done
    jmp vitals_clock_valid
vitals_clock_unstable:
    decl 20(%rsp)
    jnz vitals_clock_retry
    jmp vitals_done
vitals_clock_valid:
    # A validated lock setting for the bound player is already guarded above.
    # Once the heartbeat is fresh, finish this hot path without dereferencing
    # the manager, engine, character slots, or virtual tables.  Combined
    # outgoing settings and non-player targets continue through the complete
    # world validation path.
    mov 204(%r10),%edx
    testl $16,%edx
    jz vitals_world_validate
    testl $0xfffff8ec,%edx
    jnz vitals_world_validate
    mov %edx,%r9d
    shr $8,%r9d
    cmpl $5,%r9d
    ja vitals_world_validate
    cmp 272(%r10),%rdi
    je vitals_lock
vitals_world_validate:
    mov 204(%r10),%edx
    test %edx,%edx
    jz vitals_done
    test $0xfffff8ec,%edx
    jnz vitals_done
    shr $8,%edx
    cmp $5,%edx
    ja vitals_done
    mov 208(%r10),%rdx
    mov (%rdx),%rdx
    test %rdx,%rdx
    jz vitals_done
    cmp %rax,%rdx
    jne vitals_done
    cmp 256(%r10),%rdx
    jne vitals_done
    mov 0x1e00(%rdx),%r11
    test %r11,%r11
    jz vitals_done
    mov 216(%r10),%rdx
    cmp (%rdx),%r11
    jne vitals_done
    cmp 264(%r10),%r11
    jne vitals_done
    mov 0x2e61f8(%r11),%r8
    test %r8,%r8
    jz vitals_done
    cmp 272(%r10),%r8
    jne vitals_done
    cmpl $1,0x78(%r8)
    jne vitals_done
    mov 0x3550(%r8),%edx
    dec %edx
    cmp $19,%edx
    ja vitals_done
    imul $0x78,%rdx,%rdx
    cmp 0x2ebc28(%r11,%rdx),%r8
    jne vitals_done
    lea 0x2ebc28(%r11),%r9
    mov $20,%edx
    movl $0,20(%rsp)
vitals_unique_loop:
    cmp (%r9),%r8
    jne vitals_unique_next
    incl 20(%rsp)
vitals_unique_next:
    add $0x78,%r9
    dec %edx
    jnz vitals_unique_loop
    cmpl $1,20(%rsp)
    jne vitals_done
    mov (%r8),%rdx
    cmp 40(%r10),%rdx
    jb vitals_done
    mov 40(%r10),%r9
    add 232(%r10),%r9
    sub $0x3d0,%r9
    cmp %r9,%rdx
    ja vitals_done
    mov 224(%r10),%r9
    cmp 0x3c8(%rdx),%r9
    jne vitals_done
    mov 0x1088(%r8),%edx
    cmp $0x3f800000,%edx
    jb vitals_done
    cmp $0x461c3c00,%edx
    ja vitals_done
    cmp %r8,%rdi
    je vitals_incoming
    # Outgoing contract uses actual incoming R9, never cached attribution.
    cmp 24(%rsp),%r8
    jne vitals_done
    mov 280(%r10),%rdx
    cmp 0x188(%rsp),%rdx
    jne vitals_done
    test %rdi,%rdi
    jz vitals_done
    lea 0x2ebc28(%r11),%r9
    mov $20,%edx
vitals_nonplayer_loop:
    cmp (%r9),%rdi
    je vitals_done
    add $0x78,%r9
    dec %edx
    jnz vitals_nonplayer_loop
    mov (%rdi),%rdx
    cmp 40(%r10),%rdx
    jb vitals_done
    mov 40(%r10),%r9
    add 232(%r10),%r9
    sub $0x3d0,%r9
    cmp %r9,%rdx
    ja vitals_done
    mov 224(%r10),%r9
    cmp 0x3c8(%rdx),%r9
    jne vitals_done
    mov 0x1088(%rdi),%edx
    cmp $0x3f800000,%edx
    jb vitals_done
    cmp $0x4e6e6b28,%edx
    ja vitals_done
    mov 204(%r10),%edx
    shr $8,%edx
    test %edx,%edx
    jz vitals_done
    movss %xmm12,%xmm0
    cmp $1,%edx
    je vitals_out_two
    cmp $2,%edx
    je vitals_out_three
    cmp $3,%edx
    je vitals_out_five
    cmp $5,%edx
    jne vitals_out_ten
    # The direct hit has a validated actor, recipient and strictly negative delta.
    # Use the recipient's finite HP only for this hit. Never reduce overkill damage.
    mov 0x1088(%rdi),%edx
    cmp $0x3f800000,%edx
    jb vitals_done
    cmp $0x4e6e6b28,%edx
    ja vitals_done
    or $0x80000000,%edx
    movd %edx,%xmm0
    minss %xmm12,%xmm0
    jmp vitals_out_commit
vitals_out_ten:
    mulss vitals_ten(%rip),%xmm0
    jmp vitals_out_commit
vitals_out_two:
    mulss vitals_two(%rip),%xmm0
    jmp vitals_out_commit
vitals_out_three:
    mulss vitals_three(%rip),%xmm0
    jmp vitals_out_commit
vitals_out_five:
    mulss vitals_five(%rip),%xmm0
vitals_out_commit:
    movd %xmm0,%edx
    and $0x7fffffff,%edx
    cmp $0x4e6e6b28,%edx
    ja vitals_done
    movss %xmm0,%xmm12
    jmp vitals_done
vitals_incoming:
    mov 204(%r10),%edx
    test $16,%edx
    jnz vitals_lock
    and $3,%edx
    test %edx,%edx
    jz vitals_done
    cmp $1,%edx
    je vitals_three_quarter
    cmp $2,%edx
    je vitals_half
    mov $0x3e800000,%edx
    jmp vitals_multiply
vitals_three_quarter:
    mov $0x3f400000,%edx
    jmp vitals_multiply
vitals_half:
    mov $0x3f000000,%edx
vitals_multiply:
    movd %edx,%xmm0
    mulss %xmm0,%xmm12
    jmp vitals_done
vitals_lock:
    xorps %xmm0,%xmm0
    movss %xmm0,%xmm12
vitals_done:
    ldmxcsr 16(%rsp)
    movdqu (%rsp),%xmm0
    add $24,%rsp
    pop %r9
    pop %r8
    pop %r11
    pop %r10
    pop %rdx
    cmpq $0,0x19a410(%rax)
    jmp *vitals_stub_resume(%rip)
.p2align 3
vitals_stub_state: .quad 0
vitals_stub_resume: .quad 0
vitals_two: .float 2.0
vitals_three: .float 3.0
vitals_five: .float 5.0
vitals_ten: .float 10.0
vitals_stub_end:
