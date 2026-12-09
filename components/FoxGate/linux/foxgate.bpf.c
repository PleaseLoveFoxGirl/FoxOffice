#include <linux/bpf.h>

#define SEC(name) __attribute__((section(name), used))

/* cgroup_skb return value 0 drops the packet before it can leave/enter this cgroup. */
SEC("cgroup_skb/egress")
int foxgate_egress(struct __sk_buff *skb) { (void)skb; return 0; }

SEC("cgroup_skb/ingress")
int foxgate_ingress(struct __sk_buff *skb) { (void)skb; return 0; }

char _license[] SEC("license") = "GPL";
