#include "projection.h"
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <vulkan/vulkan.h>
#define CHECK(x)                                                                                   \
    do {                                                                                           \
        VkResult r = (x);                                                                          \
        if (r) {                                                                                   \
            fprintf(stderr, "%s: %d\n", #x, r);                                                    \
            exit(1);                                                                               \
        }                                                                                          \
    } while (0)
enum { N = 1728, BYTES = N * N * 4 };
static VkDevice d;
static VkPhysicalDevice gpu;
static VkDeviceMemory alloc(VkMemoryRequirements m, VkMemoryPropertyFlags flags) {
    VkPhysicalDeviceMemoryProperties p;
    vkGetPhysicalDeviceMemoryProperties(gpu, &p);
    for (unsigned i = 0; i < p.memoryTypeCount; i++) {
        if (!(m.memoryTypeBits & (1u << i)) || (p.memoryTypes[i].propertyFlags & flags) != flags)
            continue;
        VkDeviceMemory mem;
        VkMemoryAllocateInfo a = {.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
                                  .allocationSize = m.size,
                                  .memoryTypeIndex = i};
        CHECK(vkAllocateMemory(d, &a, 0, &mem));
        return mem;
    }
    exit(2);
}
static VkShaderModule shader(const char *file) {
    FILE *f = fopen(file, "rb");
    if (!f)
        exit(3);
    fseek(f, 0, SEEK_END);
    long n = ftell(f);
    rewind(f);
    uint32_t *buf = malloc(n);
    if (fread(buf, 1, n, f) != (size_t)n)
        exit(4);
    fclose(f);
    VkShaderModule m;
    VkShaderModuleCreateInfo ci = {
        .sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO, .codeSize = n, .pCode = buf};
    CHECK(vkCreateShaderModule(d, &ci, 0, &m));
    free(buf);
    return m;
}
int main(void) {
    VkApplicationInfo app = {.sType = VK_STRUCTURE_TYPE_APPLICATION_INFO,
                             .apiVersion = VK_API_VERSION_1_3};
    VkInstanceCreateInfo ic = {.sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO,
                               .pApplicationInfo = &app};
    VkInstance instance;
    CHECK(vkCreateInstance(&ic, 0, &instance));
    uint32_t n = 1;
    VkResult found = vkEnumeratePhysicalDevices(instance, &n, &gpu);
    if (!n || (found != VK_SUCCESS && found != VK_INCOMPLETE))
        return 6;
    VkPhysicalDeviceProperties prop;
    vkGetPhysicalDeviceProperties(gpu, &prop);
    printf("%s\n", prop.deviceName);
    VkPhysicalDeviceMultiviewFeatures mv = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTIVIEW_FEATURES, .multiview = 1};
    VkPhysicalDeviceDynamicRenderingFeatures dr = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_FEATURES,
        .pNext = &mv,
        .dynamicRendering = 1};
    float priority = 1;
    VkDeviceQueueCreateInfo qc = {.sType = VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO,
                                  .queueCount = 1,
                                  .pQueuePriorities = &priority};
    VkDeviceCreateInfo dc = {.sType = VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO,
                             .pNext = &dr,
                             .queueCreateInfoCount = 1,
                             .pQueueCreateInfos = &qc};
    CHECK(vkCreateDevice(gpu, &dc, 0, &d));
    VkQueue q;
    vkGetDeviceQueue(d, 0, 0, &q);
    VkCommandPool pool;
    VkCommandPoolCreateInfo pc = {.sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO};
    CHECK(vkCreateCommandPool(d, &pc, 0, &pool));
    VkCommandBuffer cmd;
    VkCommandBufferAllocateInfo ca = {.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
                                      .commandPool = pool,
                                      .commandBufferCount = 1};
    CHECK(vkAllocateCommandBuffers(d, &ca, &cmd));
    VkCommandBufferBeginInfo cb = {.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO};
    CHECK(vkBeginCommandBuffer(cmd, &cb));
    VkFormat fmt = VK_FORMAT_R8G8B8A8_UNORM;
    VkImage image;
    VkImageCreateInfo ii = {.sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
                            .imageType = VK_IMAGE_TYPE_2D,
                            .format = fmt,
                            .extent = {N, N, 1},
                            .mipLevels = 1,
                            .arrayLayers = 4,
                            .samples = 1,
                            .usage = VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT |
                                     VK_IMAGE_USAGE_TRANSFER_SRC_BIT};
    CHECK(vkCreateImage(d, &ii, 0, &image));
    VkMemoryRequirements m;
    vkGetImageMemoryRequirements(d, image, &m);
    VkDeviceMemory im = alloc(m, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
    CHECK(vkBindImageMemory(d, image, im, 0));
    VkBuffer b;
    VkBufferCreateInfo bi = {.sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO,
                             .size = BYTES * 4,
                             .usage = VK_BUFFER_USAGE_TRANSFER_DST_BIT};
    CHECK(vkCreateBuffer(d, &bi, 0, &b));
    vkGetBufferMemoryRequirements(d, b, &m);
    VkDeviceMemory bm =
        alloc(m, VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
    CHECK(vkBindBufferMemory(d, b, bm, 0));
    VkImageMemoryBarrier barrier = {.sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER,
                                    .dstAccessMask = VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT,
                                    .newLayout = VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
                                    .image = image,
                                    .subresourceRange = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 4}};
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT,
                         VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT, 0, 0, 0, 0, 0, 1, &barrier);
    // Recorded Frame frusta and eye offsets in metres.
    struct {
        float lens[2][4], offset[2];
        int base;
    } cam = {.offset = {-.03483f, .03483f}};
    Fov f[2] = {eyeFov(-1.656f, 1.221f, -1.736f, 1.171f), eyeFov(-1.201f, 1.675f, -1.713f, 1.177f)};
    for (int e = 0; e < 2; e++) {
        Projection p = perspective(f[e], .035f, 3000);
        cam.lens[e][0] = p.m[0][0];
        cam.lens[e][1] = p.m[1][1];
        cam.lens[e][2] = p.m[0][2];
        cam.lens[e][3] = p.m[1][2];
    }
    VkPushConstantRange range = {VK_SHADER_STAGE_VERTEX_BIT, 0, sizeof(cam)};
    VkPipelineLayout layout;
    VkPipelineLayoutCreateInfo li = {.sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,
                                     .pushConstantRangeCount = 1,
                                     .pPushConstantRanges = &range};
    CHECK(vkCreatePipelineLayout(d, &li, 0, &layout));
    VkPipelineShaderStageCreateInfo stages[] = {
        {.sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
         .stage = VK_SHADER_STAGE_VERTEX_BIT,
         .module = shader("v.spv"),
         .pName = "main"},
        {.sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
         .stage = VK_SHADER_STAGE_FRAGMENT_BIT,
         .module = shader("f.spv"),
         .pName = "main"}};
    VkPipelineVertexInputStateCreateInfo vi = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO};
    VkPipelineInputAssemblyStateCreateInfo ia = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO,
        .topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST};
    VkViewport vp = {0, 0, N, N, 0, 1};
    VkRect2D rect = {{0, 0}, {N, N}};
    VkPipelineViewportStateCreateInfo vs = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,
        .viewportCount = 1,
        .pViewports = &vp,
        .scissorCount = 1,
        .pScissors = &rect};
    VkPipelineRasterizationStateCreateInfo rs = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO, .lineWidth = 1};
    VkPipelineMultisampleStateCreateInfo ms = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO,
        .rasterizationSamples = 1};
    VkPipelineColorBlendAttachmentState ba = {.colorWriteMask = 15};
    VkPipelineColorBlendStateCreateInfo bs = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO,
        .attachmentCount = 1,
        .pAttachments = &ba};
    VkPipelineRenderingCreateInfo pr = {.sType = VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO,
                                        .colorAttachmentCount = 1,
                                        .pColorAttachmentFormats = &fmt};
    VkGraphicsPipelineCreateInfo pi = {.sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,
                                       .pNext = &pr,
                                       .stageCount = 2,
                                       .pStages = stages,
                                       .pVertexInputState = &vi,
                                       .pInputAssemblyState = &ia,
                                       .pViewportState = &vs,
                                       .pRasterizationState = &rs,
                                       .pMultisampleState = &ms,
                                       .pColorBlendState = &bs,
                                       .layout = layout};
    VkPipeline pipelines[2];
    VkImageView views[3];
    // Layers 0 and 1 share one draw. Layers 2 and 3 are the reference eyes.
    for (int i = 0; i < 3; i++) {
        pr.viewMask = i ? 0 : 3;
        if (i < 2)
            CHECK(vkCreateGraphicsPipelines(d, 0, 1, &pi, 0, &pipelines[i]));
        VkImageViewCreateInfo iv = {
            .sType = VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,
            .image = image,
            .viewType = VK_IMAGE_VIEW_TYPE_2D_ARRAY,
            .format = fmt,
            .subresourceRange = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, i ? i + 1 : 0, i ? 1 : 2}};
        CHECK(vkCreateImageView(d, &iv, 0, &views[i]));
        VkRenderingAttachmentInfo at = {.sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
                                        .imageView = views[i],
                                        .imageLayout = barrier.newLayout,
                                        .loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR,
                                        .storeOp = VK_ATTACHMENT_STORE_OP_STORE};
        VkRenderingInfo ri = {.sType = VK_STRUCTURE_TYPE_RENDERING_INFO,
                              .renderArea = rect,
                              .layerCount = 1,
                              .viewMask = pr.viewMask,
                              .colorAttachmentCount = 1,
                              .pColorAttachments = &at};
        vkCmdBeginRendering(cmd, &ri);
        vkCmdBindPipeline(cmd, VK_PIPELINE_BIND_POINT_GRAPHICS, pipelines[i != 0]);
        cam.base = i == 2;
        vkCmdPushConstants(cmd, layout, VK_SHADER_STAGE_VERTEX_BIT, 0, sizeof(cam), &cam);
        vkCmdDraw(cmd, 6, 1, 0, 0);
        vkCmdEndRendering(cmd);
    }
    barrier.srcAccessMask = barrier.dstAccessMask;
    barrier.dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
    barrier.oldLayout = barrier.newLayout;
    barrier.newLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT,
                         VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, 0, 0, 0, 1, &barrier);
    VkBufferImageCopy copy = {.imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 4},
                              .imageExtent = {N, N, 1}};
    vkCmdCopyImageToBuffer(cmd, image, barrier.newLayout, b, 1, &copy);
    VkMemoryBarrier mb = {.sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER,
                          .srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT,
                          .dstAccessMask = VK_ACCESS_HOST_READ_BIT};
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_HOST_BIT, 0, 1, &mb,
                         0, 0, 0, 0);
    CHECK(vkEndCommandBuffer(cmd));
    VkSubmitInfo si = {
        .sType = VK_STRUCTURE_TYPE_SUBMIT_INFO, .commandBufferCount = 1, .pCommandBuffers = &cmd};
    CHECK(vkQueueSubmit(q, 1, &si, 0));
    CHECK(vkQueueWaitIdle(q));
    void *data;
    CHECK(vkMapMemory(d, bm, 0, BYTES * 4, 0, &data));
    unsigned char *pixels = data;
    int bad = memcmp(pixels, pixels + 2 * BYTES, 2 * BYTES) != 0;
    for (int eye = 0; eye < 2; eye++) {
        double x[2] = {0};
        unsigned count[2] = {0};
        for (int i = 0; i < N * N; i++)
            for (int j = 0; j < 2; j++)
                if (pixels[eye * BYTES + 4 * i + j]) {
                    x[j] += i % N;
                    count[j]++;
                }
        if (!count[0] || !count[1])
            return 5;
        double delta = x[0] / count[0] - x[1] / count[1];
        printf("eye %d pixels %u/%u near-far %.3f px\n", eye, count[0], count[1], delta);
        if (fabs(delta + N * .5 * cam.offset[eye] * cam.lens[eye][0] * (1.0 - 1.0 / 8.0)) > 1)
            bad = 1;
    }
    vkUnmapMemory(d, bm);
    vkDestroyCommandPool(d, pool, 0);
    for (int i = 0; i < 3; i++)
        vkDestroyImageView(d, views[i], 0);
    for (int i = 0; i < 2; i++) {
        vkDestroyPipeline(d, pipelines[i], 0);
        vkDestroyShaderModule(d, stages[i].module, 0);
    }
    vkDestroyPipelineLayout(d, layout, 0);
    vkDestroyImage(d, image, 0);
    vkDestroyBuffer(d, b, 0);
    vkFreeMemory(d, im, 0);
    vkFreeMemory(d, bm, 0);
    vkDestroyDevice(d, 0);
    vkDestroyInstance(instance, 0);
    puts(bad ? "FAIL" : "PASS two-layer draw matches two individual eyes");
    return bad;
}
