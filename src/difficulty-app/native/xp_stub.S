.text
.p2align 4
.global xp_stub_start,xp_stub_end,xp_stub_data,xp_stub_resume
xp_stub_start:
movss 0x28(%rdx),%xmm10
pushfq
push %rax
push %r11
push %r10
push %r8
push %r9
sub $32,%rsp
movdqu %xmm0,(%rsp)
stmxcsr 16(%rsp)
.byte 0x49,0xbb
xp_stub_data: .quad 0
lock incl 124(%r11)
lock incq 88(%r11)
mov %rcx,96(%r11)
movss %xmm10,112(%r11)
movl $0,120(%r11)
mov 208(%r11),%r10d
test $1,%r10d
jnz xp_stale
mov 220(%r11),%r8d
shl $32,%r8
mov 216(%r11),%eax
or %rax,%r8
cmp 208(%r11),%r10d
jne xp_stale
mov $0x7ffe0008,%r10d
mov 4(%r10),%eax
mov (%r10),%r9d
cmp 8(%r10),%eax
jne xp_stale
shl $32,%rax
or %r9,%rax
sub %r8,%rax
jc xp_stale
cmp $5000000,%rax
jae xp_stale
mov 32(%rsp),%r9
mov 104(%r11),%rax
test %rax,%rax
jz xp_skip
mov (%rax),%rax
test %rax,%rax
jz xp_skip
cmp %rax,%rcx
jne xp_skip
cmp $-1,%r9d
je xp_recipient
cmp $9,%r9d
ja xp_skip
xp_recipient:
movd %xmm10,%eax
test %eax,%eax
jle xp_skip
cmp $0x4cbebc20,%eax
ja xp_skip
mov 76(%r11),%eax
cmp $0x3f800000,%eax
je xp_skip
cmp $0x40000000,%eax
je xp_multiply
cmp $0x40400000,%eax
je xp_multiply
cmp $0x40a00000,%eax
je xp_multiply
cmp $0x41200000,%eax
jne xp_skip
xp_multiply:
mov 16(%rsp),%eax
or $0x1f80,%eax
mov %eax,20(%rsp)
ldmxcsr 20(%rsp)
movss %xmm10,%xmm0
mulss 76(%r11),%xmm0
movd %xmm0,%eax
cmp $0x4e6e6b28,%eax
ja xp_skip
movss %xmm0,%xmm10
jmp xp_skip
xp_stale:
movl $1,120(%r11)
xp_skip:
movss %xmm10,116(%r11)
lock incl 124(%r11)
ldmxcsr 16(%rsp)
movdqu (%rsp),%xmm0
add $32,%rsp
pop %r9
pop %r8
pop %r10
pop %r11
pop %rax
popfq
mov %r9d,%ebx
mov $0x22c,%edx
.byte 0xff,0x25,0,0,0,0
xp_stub_resume: .quad 0
xp_stub_end:

