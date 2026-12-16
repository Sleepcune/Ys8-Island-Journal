.text
.p2align 4
.global xp_step
xp_step:
.global xp_patch
xp_patch:
.byte 0xf3,0x44,0x0f,0x10,0x52,0x28,0x41,0x8b,0xd9,0xba,0x2c,0x02,0x00,0x00
ret
.p2align 4
.global xp_checked
xp_checked:
push %rbx
sub $112,%rsp
mov %r8,32(%rsp)
movdqu %xmm10,48(%rsp)
movdqu xp_xmm(%rip),%xmm0
movabs $0x1111111122222222,%rax
movabs $0x3333333344444444,%r11
movabs $0x5555555566666666,%r10
stmxcsr 92(%r8)
mov %rsp,80(%r8)
stc
pushfq
popq 64(%r8)
call xp_step
mov %r8,40(%rsp)
mov 32(%rsp),%r8
mov %rax,0(%r8)
mov %r11,8(%r8)
mov %r10,16(%r8)
mov %rcx,24(%r8)
mov %rdx,32(%r8)
mov %rbx,40(%r8)
mov %r9,48(%r8)
pushfq
popq 56(%r8)
mov %rsp,72(%r8)
stmxcsr 88(%r8)
movdqu %xmm0,96(%r8)
movdqu %xmm10,112(%r8)
mov 40(%rsp),%r8
movdqu 48(%rsp),%xmm10
add $112,%rsp
pop %rbx
ret
.section .rdata,"dr"
.p2align 4
xp_xmm: .quad 0x123456789abcdef0,0xfedcba9876543210

